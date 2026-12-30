using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Identity;
using NewWebEpi.Infrastructure.Persistence;

namespace NewWebEpi.Infrastructure.Services;

public sealed class TransacaoService : ITransacaoService
{
    private readonly AppDbContext _db;
    private readonly EstoqueMotor _motor;
    private readonly ITenantContext _tenant;
    private readonly IDateTimeProvider _dt;
    private readonly INotificacaoService _notificacoes;
    private readonly IJobScheduler _jobs;
    private readonly WebhookDispatcher _webhooks;
    private readonly ICurrentUser _user;
    private readonly UserManager<ApplicationUser> _users;
    private readonly ILogger<TransacaoService> _log;
    public TransacaoService(AppDbContext db, EstoqueMotor motor, ITenantContext tenant, IDateTimeProvider dt, INotificacaoService notificacoes, IJobScheduler jobs, WebhookDispatcher webhooks, ICurrentUser user, UserManager<ApplicationUser> users, ILogger<TransacaoService> log)
    {
        _db = db; _motor = motor; _tenant = tenant; _dt = dt; _notificacoes = notificacoes; _jobs = jobs; _webhooks = webhooks; _user = user; _users = users; _log = log;
    }

    private sealed class ContextoValidacao
    {
        public Guid EmpresaId { get; init; }
        public Funcionario Func { get; init; } = null!;
        public RegraNegocio Regras { get; init; } = null!;
        public List<GrupoProduto> GrupoProdutos { get; init; } = new();
        public HashSet<Guid> Bloqueados { get; init; } = new();
        public RetiradaInput Input { get; init; } = null!;
    }

    private static RetiradaInput CopiarInput(RetiradaInput input) => new()
    {
        FuncionarioId = input.FuncionarioId,
        ArmazemId = input.ArmazemId,
        Observacao = input.Observacao,
        TipoEntrega = input.TipoEntrega,
        ChaveIdempotencia = input.ChaveIdempotencia,
        Itens = (input.Itens ?? new()).Select(i => new RetiradaItemInput
        {
            ProdutoId = i.ProdutoId, TamanhoId = i.TamanhoId, CertificadoId = i.CertificadoId,
            Quantidade = i.Quantidade, TamanhoAutorizado = i.TamanhoAutorizado,
            AutorizadoPor = i.AutorizadoPor, MotivoAutorizacao = i.MotivoAutorizacao,
            SupervisorUsuarioId = i.SupervisorUsuarioId, SupervisorSenha = i.SupervisorSenha,
            R03JaAutorizada = i.R03JaAutorizada, IsencaoR05Troca = i.IsencaoR05Troca
        }).ToList()
    };

    // BUG-051 (D3): autentica o supervisor da R03 (espelha o fallback do Ponto de Entrega).
    // BUG-101: devolve o supervisor autenticado; modo "jaAutorizado" ocorre na confirmação da
    // entrega preparada, onde o item pendente já traz o supervisor e a senha não é pedida de novo
    // (revalida apenas ativo + permissão específica + ≠ operador).
    private async Task<(string? Erro, ApplicationUser? Supervisor)> ValidarSupervisorR03Async(RetiradaItemInput item, string produtoNome, Guid empresaId, CancellationToken ct, bool jaAutorizado = false)
    {
        if (!item.SupervisorUsuarioId.HasValue)
            return ($"Informe o supervisor autorizador (conta) para o tamanho autorizado de \"{produtoNome}\" (R03).", null);
        if (!jaAutorizado && string.IsNullOrWhiteSpace(item.SupervisorSenha))
            return ($"Informe a senha do supervisor para o tamanho autorizado de \"{produtoNome}\" (R03).", null);
        var supervisor = await _db.Users.FirstOrDefaultAsync(u => u.Id == item.SupervisorUsuarioId.Value
            && u.EmpresaId == empresaId && u.Ativo && u.TipoEscopo == TipoEscopoUsuario.Empresa, ct);
        if (supervisor == null) return ($"Supervisor não encontrado ou inativo para \"{produtoNome}\" (R03).", null);
        if (_user.Id.HasValue && _user.Id.Value == supervisor.Id)
            return ($"O supervisor autorizador deve ser diferente do operador (\"{produtoNome}\") (R03).", null);
        // BUG-105: exige a permissão específica de Ponto de Entrega (decisão 25/12/2026),
        // não "qualquer Editar" — um nível só de treinamentos não autoriza mais a R03.
        var temPermissao = supervisor.NivelAcessoId.HasValue && await _db.NiveisAcessoPermissoes.AnyAsync(p =>
            p.EmpresaId == empresaId && p.NivelAcessoId == supervisor.NivelAcessoId.Value && p.Entidade == "ponto_entrega" && p.Editar, ct);
        if (!temPermissao) return ($"O supervisor informado não tem permissão de Ponto de Entrega para autorizar \"{produtoNome}\" (R03).", null);
        if (jaAutorizado) return (null, supervisor);
        // BUG-125: contador próprio de tentativas de senha de supervisor por operador (não compartilha o login).
        if (_user.Id.HasValue && !LimiteTentativasSupervisorR03.Permitido(_user.Id.Value, _dt.UtcNow))
            return ($"Muitas tentativas de senha de supervisor para \"{produtoNome}\" (R03). Aguarde um minuto e tente novamente.", null);
        if (await _users.IsLockedOutAsync(supervisor))
            return ($"Supervisor temporariamente bloqueado por tentativas inválidas (\"{produtoNome}\") (R03).", null);
        if (!await _users.CheckPasswordAsync(supervisor, item.SupervisorSenha ?? ""))
        {
            // BUG-105: NÃO alimenta o lockout Identity do supervisor (um operador malicioso
            // travava a conta dele). A contenção é o contador por operador (BUG-125).
            if (_user.Id.HasValue) LimiteTentativasSupervisorR03.RegistrarFalha(_user.Id.Value, _dt.UtcNow);
            _log.LogWarning("Senha de supervisor inválida na R03 de \"{Produto}\" (empresa {EmpresaId}, operador {Operador}).", produtoNome, empresaId, _user.Id);
            return ($"Credenciais do supervisor inválidas para \"{produtoNome}\" (R03).", null);
        }
        if (_user.Id.HasValue) LimiteTentativasSupervisorR03.RegistrarSucesso(_user.Id.Value);
        await _users.ResetAccessFailedCountAsync(supervisor);
        return (null, supervisor);
    }

    private async Task<(ContextoValidacao? Contexto, OperacaoResultado? Falha)> ConstruirValidarAsync(RetiradaInput input, bool validarEstoque, CancellationToken ct, bool validarR02 = true)
    {
        var empresaId = _tenant.EmpresaId;
        if (empresaId == null) return (null, OperacaoResultado.Falha("Empresa não identificada."));
        if (input.Itens == null || input.Itens.Count == 0) return (null, OperacaoResultado.Falha("Adicione ao menos um item à retirada."));
        if (input.Itens.Any(i => i.Quantidade <= 0)) return (null, OperacaoResultado.Falha("A quantidade dos itens deve ser maior que zero."));

        var func = await _db.Funcionarios.Include(f => f.TamanhosFixados).FirstOrDefaultAsync(f => f.Id == input.FuncionarioId && f.EmpresaId == empresaId, ct);
        if (func == null) return (null, OperacaoResultado.Falha("Funcionário não encontrado."));
        if (_tenant.SetoresPermitidos is { } permitidosRet && (func.SetorId == null || !permitidosRet.Contains(func.SetorId.Value)))
            return (null, OperacaoResultado.Falha("Funcionário fora dos setores permitidos para o seu nível de acesso."));
        if (func.Situacao != SituacaoFuncionario.Ativo) return (null, OperacaoResultado.Falha("Funcionário inativo ou desligado não pode participar de retiradas."));
        if (!await _db.Armazens.AnyAsync(a => a.Id == input.ArmazemId && a.EmpresaId == empresaId && a.Ativo, ct)) return (null, OperacaoResultado.Falha("Armazém não encontrado ou inativo."));
        if (func.GrupoId == null) return (null, OperacaoResultado.Falha("Funcionário não possui grupo de EPI definido."));

        var regras = await _db.RegrasNegocio.FirstOrDefaultAsync(r => r.EmpresaId == empresaId, ct) ?? new RegraNegocio();
        var grupoProdutos = await _db.GrupoProdutos.Include(g => g.Produto!).ThenInclude(p => p.Tamanhos)
            .Include(g => g.Produto!).ThenInclude(p => p.Certificados)
            .Where(g => g.GrupoId == func.GrupoId).ToListAsync(ct);
        if (grupoProdutos.Count == 0) return (null, OperacaoResultado.Falha("O grupo do funcionário não possui produtos previstos."));

        var bloqueados = (await _db.FuncionarioProdutosBloqueados.Where(b => b.FuncionarioId == func.Id && b.Bloqueado).Select(b => b.ProdutoId).ToListAsync(ct)).ToHashSet();

        // Histórico de retiradas do funcionário para R02 (pendências vencidas).
        // BUG-055 (D1): troca reinicia o relógio — última entrega = retiradas ∪ trocas (lado novo).
        var hist = await (
            from r in _db.Retiradas
            join it in _db.RetiradaItens on r.Id equals it.RetiradaId
            where r.FuncionarioId == func.Id && r.Status == StatusRetirada.Entregue
            select new { it.ProdutoId, Data = r.DataEntrega }).ToListAsync(ct);
        var histTroca = await (
            from t in _db.Trocas
            join ti in _db.TrocaItens on t.Id equals ti.TrocaId
            where t.FuncionarioId == func.Id && t.Status == StatusRetirada.Entregue
            select new { ProdutoId = ti.ProdutoNovoId, Data = t.DataHora }).ToListAsync(ct);
        var ultimaPorProduto = hist.Concat(histTroca)
            .GroupBy(h => h.ProdutoId).ToDictionary(g => g.Key, g => g.Max(x => x.Data));

        var erros = new List<string>();
        var vistos = new HashSet<(Guid, Guid)>();
        foreach (var item in input.Itens)
        {
            var gp = grupoProdutos.FirstOrDefault(g => g.ProdutoId == item.ProdutoId);
            if (gp?.Produto == null) { erros.Add("Produto selecionado não faz parte do grupo do funcionário (R01/R05)."); continue; }
            if (!gp.Produto.Ativo) { erros.Add($"O produto \"{gp.Produto.Nome}\" está inativo e não pode ser entregue."); continue; }
            if (bloqueados.Contains(item.ProdutoId)) { erros.Add($"O produto \"{gp.Produto.Nome}\" está bloqueado para este funcionário (R05)."); continue; }
            // R05 — período mínimo do grupo: antes da janela de vencimento, nova
            // entrega do mesmo EPI é recusada. Libera quando "a vencer" (dentro
            // da janela) ou vencido (R02 manda repor).
            // BUG-118: na troca do MESMO produto (defeito/tamanho), o item devolvido é
            // substituído — a R05 não pode bloquear; a marca só é definida pelo serviço.
            if (!item.IsencaoR05Troca && ultimaPorProduto.TryGetValue(item.ProdutoId, out var ultimaEntrega))
            {
                var vencR05 = DateOnly.FromDateTime(_dt.ParaLocal(ultimaEntrega).DateTime).AddDays(gp.PeriodoDias);
                var (statusR05, _) = Regras.CalcularStatusUso(vencR05, _dt.Hoje, regras.JanelaAvisoVencimentoDias);
                if (statusR05 == StatusUsoEpi.Ok)
                    erros.Add($"O EPI \"{gp.Produto.Nome}\" ainda está dentro do período mínimo de uso (R05). Nova entrega liberada a partir de {vencR05.AddDays(-regras.JanelaAvisoVencimentoDias):dd/MM/yyyy}.");
            }
            if (!vistos.Add((item.ProdutoId, item.TamanhoId))) { erros.Add($"Item duplicado para \"{gp.Produto.Nome}\" (duplicidade)."); continue; }
            var tam = gp.Produto.Tamanhos.FirstOrDefault(t => t.Id == item.TamanhoId);
            if (tam == null) { erros.Add($"Tamanho inválido para \"{gp.Produto.Nome}\"."); continue; }
            if (item.CertificadoId.HasValue)
            {
                var cert = gp.Produto.Certificados.FirstOrDefault(c => c.Id == item.CertificadoId);
                if (cert == null) { erros.Add($"Certificado inválido para \"{gp.Produto.Nome}\"."); continue; }
                if (cert.DataValidade.HasValue && cert.DataValidade.Value < _dt.Hoje)
                { erros.Add($"Certificado (CA {cert.Numero}) vencido em {cert.DataValidade:dd/MM/yyyy} para \"{gp.Produto.Nome}\"."); continue; }
            }

            var fix = func.TamanhosFixados.FirstOrDefault(f => f.ProdutoId == item.ProdutoId);
            if (fix?.TamanhoId != null && fix.TamanhoId != item.TamanhoId
                && Regras.BloqueiaTamanhoDiferente(fix.RegraBloqueio, regras.BloqueioTamanhoPorFuncionario) && !item.TamanhoAutorizado)
                erros.Add($"Tamanho divergente para \"{gp.Produto.Nome}\": exige autorização de supervisor e motivo (R03).");

            if (item.TamanhoAutorizado)
            {
                if (string.IsNullOrWhiteSpace(item.MotivoAutorizacao))
                    erros.Add($"Informe o motivo para o tamanho autorizado de \"{gp.Produto.Nome}\" (R03).");
                // BUG-051 (D3): supervisor autenticado (conta + senha + permissão), diferente do operador.
                // BUG-101: na confirmação da entrega preparada, o supervisor já foi autenticado e
                // apenas rechecado (sem senha nova nem AccessFailed) via marca R03JaAutorizada.
                var (supErro, supervisorAutenticado) = await ValidarSupervisorR03Async(item, gp.Produto.Nome, empresaId.Value, ct, item.R03JaAutorizada);
                if (supErro != null) erros.Add(supErro);
                // BUG-101: persiste o nome do supervisor AUTENTICADO (nunca o texto livre do formulário).
                else if (supervisorAutenticado != null)
                    item.AutorizadoPor = supervisorAutenticado.NomeExibicao ?? supervisorAutenticado.Email ?? supervisorAutenticado.UserName;
            }
        }

        // R02 — EPI vencido com retirada obrigatória precisa ser reposto na mesma retirada.
        if (validarR02)
        {
            foreach (var gp in grupoProdutos)
            {
                if (gp.Produto == null) continue;
                // BUG-123: produto inativo não pode ser entregue (validado no item acima) nem exigido
                // pela R02 — senão o funcionário fica travado para qualquer retirada.
                if (!gp.Produto.Ativo) continue;
                if (bloqueados.Contains(gp.ProdutoId)) continue;
                if (!Regras.ExigeReposicao(gp.Produto.RetiradaObrigatoria, regras.RetiradaObrigatoria)) continue;
                if (!ultimaPorProduto.TryGetValue(gp.ProdutoId, out var ultima)) continue;
                var dataUltima = DateOnly.FromDateTime(_dt.ParaLocal(ultima).DateTime);
                var vencimento = dataUltima.AddDays(gp.PeriodoDias);
                var (status, _) = Regras.CalcularStatusUso(vencimento, _dt.Hoje, regras.JanelaAvisoVencimentoDias);
                if (status == StatusUsoEpi.Vencido && !input.Itens.Any(i => i.ProdutoId == gp.ProdutoId && i.Quantidade > 0))
                    erros.Add($"Retirada obrigatória (R02): o EPI \"{gp.Produto.Nome}\" está vencido e deve ser reposto nesta retirada.");
            }
        }

        // Pré-validação de estoque (mesma condição do EstoqueMotor).
        if (validarEstoque && erros.Count == 0)
        {
            foreach (var item in input.Itens)
            {
                var gp = grupoProdutos.FirstOrDefault(g => g.ProdutoId == item.ProdutoId);
                if (gp?.Produto == null) continue;
                var tam = gp.Produto.Tamanhos.FirstOrDefault(t => t.Id == item.TamanhoId);
                if (tam == null) continue;
                var temSaldo = await _db.SaldosEstoque.AsNoTracking().AnyAsync(s => s.EmpresaId == empresaId
                    && s.ArmazemId == input.ArmazemId && s.ProdutoId == item.ProdutoId && s.TamanhoId == item.TamanhoId
                    && s.CertificadoId == item.CertificadoId && s.Quantidade >= item.Quantidade, ct);
                if (!temSaldo)
                    erros.Add($"Estoque insuficiente para \"{gp.Produto.Nome}\" ({tam.Nome}) no armazém selecionado (R06).");
            }
        }

        if (erros.Count > 0) return (null, OperacaoResultado.Falha(erros));
        return (new ContextoValidacao
        {
            EmpresaId = empresaId.Value, Func = func, Regras = regras, GrupoProdutos = grupoProdutos,
            Bloqueados = bloqueados, Input = input
        }, null);
    }

    public async Task<OperacaoResultado> ValidarRetiradaAsync(RetiradaInput input, CancellationToken ct = default)
    {
        var copia = CopiarInput(input);
        var (contexto, falha) = await ConstruirValidarAsync(copia, validarEstoque: true, ct);
        if (falha != null || contexto == null) return falha ?? OperacaoResultado.Falha("Não foi possível validar a retirada.");
        // BUG-129: a validação autentica o supervisor na cópia; devolve o nome AUTENTICADO ao
        // chamador (a entrega pendente não pode gravar o texto livre digitado no formulário).
        for (var i = 0; i < input.Itens.Count && i < copia.Itens.Count; i++)
            if (input.Itens[i].TamanhoAutorizado) input.Itens[i].AutorizadoPor = copia.Itens[i].AutorizadoPor;
        return OperacaoResultado.Sucesso(mensagem: "Pré-validação concluída.");
    }

    public async Task<OperacaoResultado> RegistrarRetiradaAsync(RetiradaInput input, CancellationToken ct = default)
    {
        var empresaId = _tenant.EmpresaId;
        if (empresaId == null) return OperacaoResultado.Falha("Empresa não identificada.");
        var config = await _db.ConfiguracoesBiometria.AsNoTracking().FirstOrDefaultAsync(c => c.EmpresaId == empresaId, ct);
        if (config?.ExigirConfirmacao == true)
            return OperacaoResultado.Falha("Esta empresa exige confirmação no Ponto de Entrega.");
        return await ExecutarRetiradaAsync(input, null, ct);
    }

    public async Task<OperacaoResultado> RegistrarRetiradaConfirmadaAsync(RetiradaInput input, ConfirmacaoRetiradaInput confirmacao, CancellationToken ct = default)
    {
        if (confirmacao == null) return await ExecutarRetiradaAsync(input, null, ct);
        return await ExecutarRetiradaAsync(input, confirmacao, ct);
    }

    private async Task<OperacaoResultado> ExecutarRetiradaAsync(RetiradaInput inputOriginal, ConfirmacaoRetiradaInput? confirmacao, CancellationToken ct)
    {
        var empresaId = _tenant.EmpresaId;
        if (empresaId == null) return OperacaoResultado.Falha("Empresa não identificada.");
        if (inputOriginal.ChaveIdempotencia.HasValue)
        {
            var existente = await _db.Retiradas.AsNoTracking().FirstOrDefaultAsync(r =>
                r.EmpresaId == empresaId && r.ChaveIdempotencia == inputOriginal.ChaveIdempotencia, ct);
            if (existente != null) return OperacaoResultado.Sucesso(existente.Id, "Retirada já registrada.");
        }
        var agora = _dt.UtcNow;
        var config = await _db.ConfiguracoesBiometria.AsNoTracking().FirstOrDefaultAsync(c => c.EmpresaId == empresaId, ct)
            ?? new ConfiguracaoBiometria { EmpresaId = empresaId.Value, LimiarSimilaridade = RegrasBiometria.LimiarPadrao, ExigirVivacidade = true, ExigirConfirmacao = false };

        EntregaPendente? pendente = null;
        VerificacaoFacial? verificacao = null;
        Guid? supervisorId = null;
        string? supervisorNome = null;
        string? motivoFallback = null;
        var input = CopiarInput(inputOriginal);

        if (confirmacao != null)
        {
            if (!confirmacao.EntregaPendenteId.HasValue) return OperacaoResultado.Falha("Sessão de entrega inválida.");
            pendente = await _db.EntregasPendentes.Include(p => p.Itens)
                .FirstOrDefaultAsync(p => p.Id == confirmacao.EntregaPendenteId.Value && p.EmpresaId == empresaId.Value, ct);
            if (pendente == null) return OperacaoResultado.Falha("Sessão de entrega não encontrada.");
            if (pendente.Status == StatusEntregaPendente.Confirmada)
            {
                var existente = await _db.ConfirmacoesEntrega.AsNoTracking().FirstOrDefaultAsync(c => c.EmpresaId == empresaId && c.EntregaId == pendente.Id, ct);
                return OperacaoResultado.Sucesso(existente?.RetiradaId ?? pendente.RetiradaId, "Entrega já confirmada.");
            }
            if (pendente.Status != StatusEntregaPendente.AguardandoConfirmacao)
                return OperacaoResultado.Falha("Esta sessão de entrega não está mais aguardando confirmação.");
            if (pendente.ExpiraEmUtc <= agora)
            {
                pendente.Status = StatusEntregaPendente.Expirada;
                await _db.SaveChangesAsync(ct);
                return OperacaoResultado.Falha("Sessão de entrega expirada. Prepare a entrega novamente.");
            }
            if (pendente.FuncionarioId != inputOriginal.FuncionarioId || pendente.ArmazemId != inputOriginal.ArmazemId)
                return OperacaoResultado.Falha("A sessão de entrega não corresponde ao funcionário ou armazém informado.");
            if (confirmacao.PontoEntregaId.HasValue && confirmacao.PontoEntregaId.Value != pendente.PontoEntregaId)
                return OperacaoResultado.Falha("Sessão de entrega de outro ponto de entrega.");
            var ponto = await _db.PontosEntrega.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pendente.PontoEntregaId
                && p.EmpresaId == empresaId.Value && p.Ativo && p.RevogadoEmUtc == null, ct);
            if (ponto == null) return OperacaoResultado.Falha("Ponto de entrega inativo ou revogado.");

            // A sessão preparada é a fonte de verdade dos itens.
            input.FuncionarioId = pendente.FuncionarioId;
            input.ArmazemId = pendente.ArmazemId;
            input.Observacao = pendente.Observacao;
            input.Itens = pendente.Itens.Select(i => new RetiradaItemInput
            {
                ProdutoId = i.ProdutoId, TamanhoId = i.TamanhoId, CertificadoId = i.CertificadoId, Quantidade = i.Quantidade,
                TamanhoAutorizado = i.TamanhoAutorizado, AutorizadoPor = i.AutorizadoPor, MotivoAutorizacao = i.MotivoAutorizacao,
                // BUG-101: o supervisor autenticado na preparação (gravado pelo servidor) viaja no item;
                // a senha NÃO é pedida de novo na confirmação.
                SupervisorUsuarioId = i.SupervisorUsuarioId,
                R03JaAutorizada = i.TamanhoAutorizado
            }).ToList();

            // BUG-101: R03 já autorizada na preparação — revalida supervisor ativo/permissão/≠operador.
            // A marca "já autorizado" só vale para itens montados da sessão pendente (nunca do formulário).
            foreach (var itemPendente in input.Itens.Where(i => i.TamanhoAutorizado))
            {
                var (erroR03, sup) = await ValidarSupervisorR03Async(itemPendente, "item", empresaId.Value, ct, jaAutorizado: true);
                if (erroR03 != null) return OperacaoResultado.Falha(erroR03);
                if (sup != null)
                    itemPendente.AutorizadoPor = sup.NomeExibicao ?? sup.Email ?? sup.UserName;
            }

            switch (confirmacao.Metodo)
            {
                case MetodoConfirmacaoEntrega.BiometriaFacial:
                    if (!confirmacao.VerificacaoFacialId.HasValue) return OperacaoResultado.Falha("Verificação facial obrigatória para confirmar a entrega.");
                    verificacao = await _db.VerificacoesFaciais.FirstOrDefaultAsync(v => v.Id == confirmacao.VerificacaoFacialId.Value && v.EmpresaId == empresaId.Value, ct);
                    if (verificacao == null) return OperacaoResultado.Falha("Verificação facial não encontrada.");
                    if (verificacao.EntregaId != pendente.Id) return OperacaoResultado.Falha("Verificação facial pertence a outra entrega.");
                    if (verificacao.FuncionarioId != input.FuncionarioId) return OperacaoResultado.Falha("Verificação facial de outro funcionário.");
                    if (verificacao.PontoEntregaId != pendente.PontoEntregaId) return OperacaoResultado.Falha("Verificação facial de outro ponto de entrega.");
                    if (!RegrasBiometria.VerificacaoConfirmavelAposConclusao(verificacao.Resultado, verificacao.ConcluidaEmUtc, verificacao.UsadaEmUtc, agora))
                        return OperacaoResultado.Falha("A verificação facial não está aprovada, expirou ou já foi utilizada.");
                    if (!RegrasBiometria.ScoreAprovado(verificacao.ScoreSimilaridade ?? 0m, config.LimiarSimilaridade))
                        return OperacaoResultado.Falha("Similaridade facial abaixo do limiar configurado.");
                    if (!RegrasBiometria.LivenessAprovada(verificacao.VivacidadeAprovada ?? false, config.ExigirVivacidade))
                        return OperacaoResultado.Falha("Vivacidade facial não aprovada.");
                    var biometriaAtiva = await _db.FuncionarioBiometrias.AnyAsync(b => b.EmpresaId == empresaId.Value && b.FuncionarioId == input.FuncionarioId && b.Status == StatusBiometria.Ativa, ct);
                    if (!biometriaAtiva) return OperacaoResultado.Falha("Biometria facial do funcionário não está ativa.");
                    if (verificacao.FuncionarioBiometriaId.HasValue)
                    {
                        var bioUsadaAtiva = await _db.FuncionarioBiometrias.AnyAsync(b => b.Id == verificacao.FuncionarioBiometriaId.Value && b.EmpresaId == empresaId.Value && b.Status == StatusBiometria.Ativa, ct);
                        if (!bioUsadaAtiva) return OperacaoResultado.Falha("O template biométrico usado na verificação foi revogado.");
                    }
                    break;

                case MetodoConfirmacaoEntrega.SenhaDispositivo:
                {
                    if (!config.PermitirFallbackSenha) return OperacaoResultado.Falha("O fallback por senha do dispositivo não está habilitado para esta empresa.");
                    var funcSenha = await _db.Funcionarios.AsNoTracking().FirstOrDefaultAsync(f => f.Id == input.FuncionarioId && f.EmpresaId == empresaId, ct);
                    if (funcSenha == null) return OperacaoResultado.Falha("Funcionário não encontrado.");
                    if (!RegrasBiometria.PodeUsarFallbackSenha(config.PermitirFallbackSenha, funcSenha.SenhaDispositivoHash))
                        return OperacaoResultado.Falha("Este funcionário não possui senha do dispositivo cadastrada.");
                    if (!SenhaDispositivo.Verificar(confirmacao.SenhaDispositivo, funcSenha.SenhaDispositivoHash))
                        return OperacaoResultado.Falha("Senha do dispositivo inválida.");
                    motivoFallback = "Senha do dispositivo";
                    break;
                }

                case MetodoConfirmacaoEntrega.AutorizacaoSupervisor:
                {
                    if (!config.PermitirFallbackSupervisor) return OperacaoResultado.Falha("A autorização por supervisor não está habilitada para esta empresa.");
                    if (!confirmacao.SupervisorUsuarioId.HasValue) return OperacaoResultado.Falha("Informe o supervisor autorizador.");
                    motivoFallback = (confirmacao.MotivoFallback ?? "").Trim();
                    if (motivoFallback.Length == 0) return OperacaoResultado.Falha("Informe o motivo da autorização do supervisor.");
                    var supervisor = await _db.Users.FirstOrDefaultAsync(u => u.Id == confirmacao.SupervisorUsuarioId.Value
                        && u.EmpresaId == empresaId && u.Ativo && u.TipoEscopo == TipoEscopoUsuario.Empresa, ct);
                    if (supervisor == null) return OperacaoResultado.Falha("Supervisor não encontrado ou inativo nesta empresa.");
                    if (pendente.OperadorUsuarioId == supervisor.Id || (_user.Id.HasValue && _user.Id.Value == supervisor.Id))
                        return OperacaoResultado.Falha("O supervisor autorizador deve ser diferente do operador da entrega.");
                    if (string.IsNullOrWhiteSpace(confirmacao.SupervisorSenha)) return OperacaoResultado.Falha("Informe a senha do supervisor.");
                    var temPermissao = supervisor.NivelAcessoId.HasValue && await _db.NiveisAcessoPermissoes.AnyAsync(p =>
                        p.EmpresaId == empresaId && p.NivelAcessoId == supervisor.NivelAcessoId.Value && p.Entidade == "ponto_entrega" && p.Editar, ct);
                    if (!temPermissao) return OperacaoResultado.Falha("O usuário informado não tem permissão de Ponto de Entrega.");
                    var operadorLimite = _user.Id ?? pendente.OperadorUsuarioId;
                    // BUG-125: contador próprio por operador para a senha de supervisor do fallback.
                    if (!LimiteTentativasSupervisorR03.Permitido(operadorLimite, _dt.UtcNow))
                        return OperacaoResultado.Falha("Muitas tentativas de senha de supervisor. Aguarde um minuto e tente novamente.");
                    if (await _users.IsLockedOutAsync(supervisor))
                        return OperacaoResultado.Falha("Supervisor temporariamente bloqueado por tentativas inválidas. Tente novamente em 15 minutos.");
                    if (!await _users.CheckPasswordAsync(supervisor, confirmacao.SupervisorSenha))
                    {
                        // BUG-087/BUG-125: contenção — não alimenta o lockout Identity por terceiros; usa o contador por operador.
                        LimiteTentativasSupervisorR03.RegistrarFalha(operadorLimite, _dt.UtcNow);
                        _log.LogWarning("Senha de supervisor inválida na confirmação da entrega {EntregaId} (operador {Operador}).", pendente.Id, _user.Id);
                        return OperacaoResultado.Falha("Credenciais do supervisor inválidas.");
                    }
                    LimiteTentativasSupervisorR03.RegistrarSucesso(operadorLimite);
                    await _users.ResetAccessFailedCountAsync(supervisor);
                    supervisorId = supervisor.Id;
                    supervisorNome = supervisor.NomeExibicao ?? supervisor.Email ?? supervisor.UserName;
                    break;
                }

                default:
                    // BUG-062: enum fora do intervalo falha fechado (nunca confirma sem método válido).
                    return OperacaoResultado.Falha("Método de confirmação inválido.");
            }
        }
        else if (config.ExigirConfirmacao)
        {
            return OperacaoResultado.Falha("Esta empresa exige confirmação no Ponto de Entrega.");
        }

        Funcionario func;
        Retirada retirada;
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            // BUG-126: serializa as transações do funcionário ANTES de validar R02/R04/R05 — duas
            // retiradas simultâneas do mesmo funcionário não podem validar juntas e furar o período mínimo.
            if (!await AppLock.TentarLockAsync(_db, AppLock.RecursoFuncionario(empresaId.Value, input.FuncionarioId), ct))
            {
                await tx.RollbackAsync(ct);
                _db.ChangeTracker.Clear();
                return OperacaoResultado.Falha("Não foi possível bloquear as transações deste funcionário. Tente novamente.");
            }
            // Revalidação dentro da transação (após o lock): R01–R06 + estoque com estado consistente.
            var (contexto, falhaValidacao) = await ConstruirValidarAsync(input, validarEstoque: true, ct);
            if (falhaValidacao != null || contexto == null)
            {
                await tx.RollbackAsync(ct);
                _db.ChangeTracker.Clear();
                return falhaValidacao ?? OperacaoResultado.Falha("Não foi possível validar a retirada.");
            }
            func = contexto.Func;
            var regras = contexto.Regras;
            var grupoProdutos = contexto.GrupoProdutos;

            retirada = new Retirada
            {
                EmpresaId = empresaId.Value,
                FuncionarioId = func.Id,
                ArmazemId = input.ArmazemId,
                Status = StatusRetirada.Entregue,
                TipoEntrega = string.IsNullOrWhiteSpace(input.TipoEntrega) ? "Normal" : input.TipoEntrega,
                StatusAprovacao = "Aprovada",
                Origem = confirmacao != null ? OrigemTransacao.PontoEntrega : OrigemTransacao.Web,
                StatusEntrega = StatusEntrega.Sucesso,
                DataEntrega = agora,
                Observacao = input.Observacao,
                UsuarioRegistroId = _user.Id,
                ChaveIdempotencia = input.ChaveIdempotencia,
                CriadoEmUtc = agora
            };

            // BUG-102: pré-adquire os locks de saldo em ordem determinística (como na troca) —
            // duas retiradas com os mesmos produtos em ordem inversa não deadlockam entre si.
            var recursosRetirada = input.Itens
                .Select(i => AppLock.RecursoSaldo(input.ArmazemId, i.ProdutoId, i.TamanhoId, i.CertificadoId))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(x => x, StringComparer.Ordinal);
            foreach (var recurso in recursosRetirada)
            {
                if (!await AppLock.TentarLockAsync(_db, recurso, ct))
                {
                    await tx.RollbackAsync(ct);
                    _db.ChangeTracker.Clear();
                    return OperacaoResultado.Falha("Não foi possível bloquear os saldos da retirada. Tente novamente.");
                }
            }

            foreach (var item in input.Itens)
            {
                var gp = grupoProdutos.First(g => g.ProdutoId == item.ProdutoId);
                var produto = gp.Produto!;
                var tam = produto.Tamanhos.First(t => t.Id == item.TamanhoId);
                var cert = item.CertificadoId.HasValue ? produto.Certificados.FirstOrDefault(c => c.Id == item.CertificadoId) : null;
                var baixou = await _motor.BaixarAsync(input.ArmazemId, produto.Id, tam.Id, item.CertificadoId, item.Quantidade,
                    TipoMovimentacao.Saida, OrigemMovimentacao.Retirada, retirada.Id, "Retirada de EPI", _user.Id, ct);
                if (!baixou)
                {
                    await tx.RollbackAsync(ct);
                    _db.ChangeTracker.Clear();
                    return OperacaoResultado.Falha($"Estoque insuficiente para \"{produto.Nome}\" ({tam.Nome}) no armazém selecionado (R06).");
                }
                retirada.Itens.Add(new RetiradaItem
                {
                    EmpresaId = empresaId.Value,
                    RetiradaId = retirada.Id,
                    ProdutoId = produto.Id,
                    TamanhoId = tam.Id,
                    CertificadoId = item.CertificadoId,
                    Quantidade = item.Quantidade,
                    TotalUnidades = item.Quantidade * (produto.UnidadesPorEmbalagem ?? 1),
                    TempoMaxUsoDias = produto.TempoMaximoUsoDias,
                    CodigoTamanho = tam.Codigo,
                    CaNumero = cert?.Numero,
                    TamanhoAutorizado = item.TamanhoAutorizado,
                    AutorizadoPor = item.TamanhoAutorizado ? item.AutorizadoPor?.Trim() : null,
                    MotivoAutorizacao = item.TamanhoAutorizado ? item.MotivoAutorizacao?.Trim() : null
                });
            }
            _db.Retiradas.Add(retirada);

            // R04 — captura automática de tamanhos (primeira retirada de produto com múltiplos tamanhos).
            if (regras.CapturaAutomaticaTamanhos)
            {
                foreach (var item in input.Itens.Where(i => !i.TamanhoAutorizado))
                {
                    var gp = grupoProdutos.First(g => g.ProdutoId == item.ProdutoId);
                    if (gp.Produto!.Tamanhos.Count <= 1) continue;
                    var fix = func.TamanhosFixados.FirstOrDefault(f => f.ProdutoId == item.ProdutoId);
                    if (fix == null)
                    {
                        var novo = new FuncionarioTamanhoFixado
                        {
                            EmpresaId = empresaId.Value, FuncionarioId = func.Id, ProdutoId = item.ProdutoId,
                            TamanhoId = item.TamanhoId, TamanhoSugeridoId = item.TamanhoId, RegraBloqueio = 0, AtualizadoEmUtc = agora
                        };
                        func.TamanhosFixados.Add(novo);
                        _db.FuncionarioTamanhosFixados.Add(novo);
                    }
                    else if (fix.TamanhoId == null && fix.RegraBloqueio != 2)
                    {
                        fix.TamanhoId = item.TamanhoId;
                        fix.AtualizadoEmUtc = agora;
                    }
                }
            }

            if (confirmacao != null && pendente != null)
            {
                string codigo;
                do { codigo = CodigoEntrega.Gerar(); }
                while (await _db.ConfirmacoesEntrega.AnyAsync(c => c.EmpresaId == empresaId && c.CodigoVerificacao == codigo, ct));

                _db.ConfirmacoesEntrega.Add(new ConfirmacaoEntrega
                {
                    EmpresaId = empresaId.Value, EntregaId = pendente.Id, RetiradaId = retirada.Id, FuncionarioId = func.Id,
                    PontoEntregaId = pendente.PontoEntregaId, OperadorUsuarioId = _user.Id ?? pendente.OperadorUsuarioId,
                    Metodo = confirmacao.Metodo, VerificacaoFacialId = verificacao?.Id, SupervisorUsuarioId = supervisorId,
                    SupervisorNome = supervisorNome, MotivoFallback = motivoFallback, CodigoVerificacao = codigo,
                    ConfirmadoEmUtc = agora, Ip = _user.Ip, UserAgent = _user.UserAgent,
                    Origem = pendente.Origem, ClientId = pendente.ClientId ?? confirmacao.ClientId
                });
                pendente.Status = StatusEntregaPendente.Confirmada;
                pendente.ConfirmadaEmUtc = agora;
                pendente.RetiradaId = retirada.Id;
                if (verificacao != null) verificacao.UsadaEmUtc = agora;

                _db.LogsOperacionais.Add(new LogOperacional
                {
                    EmpresaId = empresaId.Value, Categoria = "Entrega", Acao = "ConfirmarEntrega",
                    Titulo = $"Entrega confirmada para {func.Nome}",
                    Descricao = $"{retirada.Itens.Count} item(ns) entregue(s) via {confirmacao.Metodo}.",
                    Origem = OrigemLog.Usuario, UsuarioId = _user.Id,
                    DetalhesJson = JsonSerializer.Serialize(new
                    {
                        entregaId = pendente.Id, retiradaId = retirada.Id, metodo = confirmacao.Metodo.ToString(),
                        codigoVerificacao = codigo, verificacaoFacialId = verificacao?.Id,
                        score = verificacao?.ScoreSimilaridade, vivacidade = verificacao?.VivacidadeAprovada,
                        engine = verificacao?.Engine, modeloVersao = verificacao?.ModeloVersao,
                        supervisorUsuarioId = supervisorId, motivoFallback
                    }),
                    CriadoEmUtc = agora
                });
                _db.AuditLogs.Add(new AuditLog
                {
                    EmpresaId = empresaId.Value, UsuarioId = _user.Id, UsuarioNome = _user.Nome ?? "Sistema",
                    UsuarioEmail = _user.Email, Origem = _user.IsAdminRC ? "AdminRC" : (_user.Id.HasValue ? "Web" : "Sistema"),
                    Acao = "ConfirmarEntrega", Entidade = "Retirada", EntidadeId = retirada.Id.ToString(),
                    Descricao = $"Recebimento confirmado via {confirmacao.Metodo} (código {codigo}).",
                    DadosDepois = JsonSerializer.Serialize(new
                    {
                        entregaId = pendente.Id, retiradaId = retirada.Id, pontoEntregaId = pendente.PontoEntregaId,
                        metodo = confirmacao.Metodo.ToString(), verificacaoFacialId = verificacao?.Id,
                        score = verificacao?.ScoreSimilaridade, vivacidade = verificacao?.VivacidadeAprovada,
                        engine = verificacao?.Engine, modeloVersao = verificacao?.ModeloVersao,
                        supervisorUsuarioId = supervisorId, motivoFallback, codigoVerificacao = codigo
                    }),
                    Ip = _user.Ip, UserAgent = _user.UserAgent, CriadoEmUtc = agora
                });
            }

            _db.LogsOperacionais.Add(new LogOperacional
            {
                EmpresaId = empresaId.Value,
                Categoria = "Retiradas",
                Acao = "RegistrarRetirada",
                Titulo = $"Retirada registrada para {func.Nome}",
                Descricao = $"{retirada.Itens.Count} item(ns) entregue(s).",
                Origem = OrigemLog.Usuario,
                UsuarioId = _user.Id,
                DetalhesJson = JsonSerializer.Serialize(new { retiradaId = retirada.Id, funcionarioId = func.Id, itens = retirada.Itens.Count }),
                CriadoEmUtc = agora
            });

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            _log.LogError(ex, "Conflito de concorrência ao confirmar retirada da empresa {EmpresaId} para o funcionário {FuncionarioId}.", empresaId, inputOriginal.FuncionarioId);
            await tx.RollbackAsync(ct);
            _db.ChangeTracker.Clear();
            var existente = pendente == null ? null : await _db.ConfirmacoesEntrega.AsNoTracking().FirstOrDefaultAsync(c => c.EmpresaId == empresaId && c.EntregaId == pendente.Id, ct);
            if (existente != null) return OperacaoResultado.Sucesso(existente.RetiradaId, "Entrega já confirmada.");
            return OperacaoResultado.Falha("Não foi possível confirmar a entrega por conflito de concorrência. Tente novamente.");
        }
        catch (DbUpdateException ex)
        {
            _log.LogError(ex, "Falha ao salvar retirada da empresa {EmpresaId} para o funcionário {FuncionarioId}.", empresaId, inputOriginal.FuncionarioId);
            await tx.RollbackAsync(ct);
            _db.ChangeTracker.Clear();
            var existente = pendente == null ? null : await _db.ConfirmacoesEntrega.AsNoTracking().FirstOrDefaultAsync(c => c.EmpresaId == empresaId && c.EntregaId == pendente.Id, ct);
            if (existente != null) return OperacaoResultado.Sucesso(existente.RetiradaId, "Entrega já confirmada.");
            if (inputOriginal.ChaveIdempotencia.HasValue)
            {
                var porChave = await _db.Retiradas.AsNoTracking().FirstOrDefaultAsync(r =>
                    r.EmpresaId == empresaId && r.ChaveIdempotencia == inputOriginal.ChaveIdempotencia, ct);
                if (porChave != null) return OperacaoResultado.Sucesso(porChave.Id, "Retirada já registrada.");
            }
            return OperacaoResultado.Falha("Não foi possível confirmar a entrega (conflito de dados). Tente novamente.");
        }
        // BUG-102: timeout de applock/deadlock também vira erro de negócio (espelha devolução/troca) em vez de 500.
        catch (OperacaoBloqueadaException ex)
        {
            _log.LogWarning(ex, "Retirada bloqueada por concorrência da empresa {EmpresaId} para o funcionário {FuncionarioId}.", empresaId, inputOriginal.FuncionarioId);
            await tx.RollbackAsync(ct);
            _db.ChangeTracker.Clear();
            return OperacaoResultado.Falha(ex.Message);
        }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number is 1205 or 1222)
        {
            _log.LogWarning(ex, "Deadlock/timeout de lock ao salvar retirada da empresa {EmpresaId} para o funcionário {FuncionarioId}.", empresaId, inputOriginal.FuncionarioId);
            await tx.RollbackAsync(ct);
            _db.ChangeTracker.Clear();
            return OperacaoResultado.Falha("Operação bloqueada por concorrência. Tente novamente.");
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }

        await DispararPosRetiradaAsync(empresaId.Value, retirada, func.Nome, ct);
        return OperacaoResultado.Sucesso(retirada.Id, confirmacao != null ? "Entrega confirmada com sucesso." : "Retirada registrada com sucesso.");
    }

    private async Task DispararPosRetiradaAsync(Guid empresaId, Retirada retirada, string nomeFuncionario, CancellationToken ct)
    {
        try
        {
            // BUG-088: enfileira (não bloqueia a entrega); dedup fica no NotificacaoService.
            _jobs.AgendarNotificacoes(empresaId, TipoAlerta.EstoqueBaixo);
            // BUG-111: tempo de uso recalculado logo após a transação (sem esperar o job das 03:00).
            _jobs.AgendarCalculoUso(empresaId);
        }
        catch (Exception ex) { _log.LogWarning(ex, "Falha ao enfileirar tarefas pós-retirada da empresa {EmpresaId}.", empresaId); }
        try
        {
            await _webhooks.EnviarAsync(empresaId, "retirada.criada", new { retiradaId = retirada.Id, funcionario = nomeFuncionario, dataEntrega = retirada.DataEntrega }, ct);
        }
        catch { }
        foreach (var item in retirada.Itens)
        {
            try { await _webhooks.EnviarEstoqueBaixoAsync(empresaId, retirada.ArmazemId, item.ProdutoId, item.TamanhoId, ct); }
            catch { }
        }
    }

    private async Task<bool> RetiradaItemPertenceAsync(Guid funcionarioId, Guid produtoId, Guid tamanhoId, Guid retiradaItemId, CancellationToken ct) =>
        await (
            from r in _db.Retiradas
            join it in _db.RetiradaItens on r.Id equals it.RetiradaId
            where r.FuncionarioId == funcionarioId && r.Status == StatusRetirada.Entregue
                  && it.Id == retiradaItemId && it.ProdutoId == produtoId && it.TamanhoId == tamanhoId
            select it.Id).AnyAsync(ct);

    private async Task<decimal> QuantidadeDisponivelAsync(Guid funcionarioId, Guid produtoId, Guid tamanhoId, Guid? certificadoId, CancellationToken ct)
    {
        // BUG-049/060: disponível por (produto, tamanho, CA) = retiradas + recebido-em-troca
        // − devolvido − trocado-devolvido. O lado novo da troca soma (item recebido volta a ser devolvível).
        var retirado = await (
            from r in _db.Retiradas
            join it in _db.RetiradaItens on r.Id equals it.RetiradaId
            where r.FuncionarioId == funcionarioId && r.Status == StatusRetirada.Entregue
                  && it.ProdutoId == produtoId && it.TamanhoId == tamanhoId && it.CertificadoId == certificadoId
            select it.Quantidade).SumAsync(ct);
        var recebidoTroca = await (
            from t in _db.Trocas
            join ti in _db.TrocaItens on t.Id equals ti.TrocaId
            where t.FuncionarioId == funcionarioId && t.Status == StatusRetirada.Entregue
                  && ti.ProdutoNovoId == produtoId && ti.TamanhoNovoId == tamanhoId && ti.CertificadoNovoId == certificadoId
            select ti.Quantidade).SumAsync(ct);
        var devolvido = await _db.DevolucaoItens.Where(di => di.ProdutoId == produtoId && di.TamanhoId == tamanhoId && di.CertificadoId == certificadoId
                && _db.Devolucoes.Any(d => d.Id == di.DevolucaoId && d.FuncionarioId == funcionarioId && d.Status == StatusRetirada.Entregue))
            .SumAsync(di => di.Quantidade, ct);
        var trocado = await (from t in _db.Trocas
                             join ti in _db.TrocaItens on t.Id equals ti.TrocaId
                             where t.FuncionarioId == funcionarioId && t.Status == StatusRetirada.Entregue
                                   && ti.ProdutoDevolvidoId == produtoId && ti.TamanhoDevolvidoId == tamanhoId && ti.CertificadoDevolvidoId == certificadoId
                             select ti.Quantidade).SumAsync(ct);
        return retirado + recebidoTroca - devolvido - trocado;
    }

    private async Task<decimal> QuantidadeRetiradaDisponivelAsync(Guid funcionarioId, Guid produtoId, Guid tamanhoId, Guid? retiradaItemId, CancellationToken ct)
    {
        // O RetiradaItemId valida a posse; o saldo é por (produto, tamanho, CA) — ver QuantidadeDisponivelAsync.
        if (retiradaItemId.HasValue && !await RetiradaItemPertenceAsync(funcionarioId, produtoId, tamanhoId, retiradaItemId.Value, ct))
            return 0m;
        return await QuantidadeDisponivelAsync(funcionarioId, produtoId, tamanhoId, null, ct);
    }

    public async Task<OperacaoResultado> RegistrarDevolucaoAsync(DevolucaoInput input, CancellationToken ct = default)
    {
        var empresaId = _tenant.EmpresaId;
        if (empresaId == null) return OperacaoResultado.Falha("Empresa não identificada.");
        if (input.Itens == null || input.Itens.Count == 0) return OperacaoResultado.Falha("Adicione ao menos um item à devolução.");
        if (input.Itens.Any(i => i.Quantidade <= 0)) return OperacaoResultado.Falha("A quantidade deve ser maior que zero.");
        var func = await _db.Funcionarios.FirstOrDefaultAsync(f => f.Id == input.FuncionarioId, ct);
        if (func == null) return OperacaoResultado.Falha("Funcionário não encontrado.");
        if (_tenant.SetoresPermitidos is { } permitidosDev && (func.SetorId == null || !permitidosDev.Contains(func.SetorId.Value)))
            return OperacaoResultado.Falha("Funcionário fora dos setores permitidos para o seu nível de acesso.");
        if (!await _db.Armazens.AnyAsync(a => a.Id == input.ArmazemId && a.Ativo, ct)) return OperacaoResultado.Falha("Armazém não encontrado ou inativo.");
        if (input.ChaveIdempotencia.HasValue)
        {
            var existenteDev = await _db.Devolucoes.AsNoTracking().FirstOrDefaultAsync(d =>
                d.EmpresaId == empresaId.Value && d.ChaveIdempotencia == input.ChaveIdempotencia.Value, ct);
            if (existenteDev != null) return OperacaoResultado.Sucesso(existenteDev.Id, "Devolução já registrada.");
        }

        var erros = new List<string>();
        var produtos = new Dictionary<Guid, Produto>();
        foreach (var item in input.Itens)
        {
            var produto = await _db.Produtos.Include(p => p.Tamanhos).FirstOrDefaultAsync(p => p.Id == item.ProdutoId, ct);
            if (produto == null) { erros.Add("Produto não encontrado."); continue; }
            if (produto.Tamanhos.All(t => t.Id != item.TamanhoId)) { erros.Add($"Tamanho inválido para \"{produto.Nome}\"."); continue; }
            if (item.CertificadoId.HasValue && !await _db.ProdutoCertificados.AnyAsync(c => c.Id == item.CertificadoId && c.ProdutoId == produto.Id, ct))
            { erros.Add($"Certificado inválido para \"{produto.Nome}\"."); continue; }
            produtos[produto.Id] = produto;
        }
        if (erros.Count > 0) return OperacaoResultado.Falha(erros);

        var devolucao = new Devolucao
        {
            EmpresaId = empresaId.Value, FuncionarioId = func.Id, ArmazemId = input.ArmazemId, Status = StatusRetirada.Entregue,
            Origem = OrigemTransacao.Web, DataHora = _dt.UtcNow, Observacao = input.Observacao, UsuarioId = _user.Id, CriadoEmUtc = _dt.UtcNow,
            ChaveIdempotencia = input.ChaveIdempotencia
        };
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            if (!await AppLock.TentarLockAsync(_db, AppLock.RecursoFuncionario(empresaId.Value, func.Id), ct))
            {
                await tx.RollbackAsync(ct);
                return OperacaoResultado.Falha("Não foi possível bloquear as transações deste funcionário. Tente novamente.");
            }

            // R07 dentro da transação e serializado por funcionário (evita duas devoluções simultâneas).
            // BUG-049: o saldo é por (produto, tamanho, CA) — dono do crédito é o certificado informado.
            foreach (var grupo in input.Itens.Where(i => produtos.ContainsKey(i.ProdutoId)).GroupBy(i => new { i.ProdutoId, i.TamanhoId, i.CertificadoId }))
            {
                var produto = produtos[grupo.Key.ProdutoId];
                foreach (var retiradaItemId in grupo.Select(i => i.RetiradaItemId).Where(id => id.HasValue).Select(id => id!.Value).Distinct())
                {
                    if (!await RetiradaItemPertenceAsync(func.Id, grupo.Key.ProdutoId, grupo.Key.TamanhoId, retiradaItemId, ct))
                        erros.Add($"Item de retirada inválido para \"{produto.Nome}\".");
                }
                var disponivel = await QuantidadeDisponivelAsync(func.Id, grupo.Key.ProdutoId, grupo.Key.TamanhoId, grupo.Key.CertificadoId, ct);
                var total = grupo.Sum(i => i.Quantidade);
                if (total > disponivel)
                    erros.Add($"Quantidade devolvida de \"{produto.Nome}\" excede a quantidade retirada ({disponivel:0.####}) (R07).");
            }
            if (erros.Count > 0)
            {
                await tx.RollbackAsync(ct);
                return OperacaoResultado.Falha(erros);
            }

            foreach (var item in input.Itens)
            {
                var produto = produtos[item.ProdutoId];
                devolucao.Itens.Add(new DevolucaoItem
                {
                    EmpresaId = empresaId.Value, DevolucaoId = devolucao.Id, RetiradaItemId = item.RetiradaItemId,
                    ProdutoId = item.ProdutoId, TamanhoId = item.TamanhoId, CertificadoId = item.CertificadoId,
                    Quantidade = item.Quantidade, TotalUnidades = item.Quantidade * (produto.UnidadesPorEmbalagem ?? 1)
                });
                if (produto.PermiteDevolucao)
                {
                    await _motor.EntrarAsync(input.ArmazemId, produto.Id, item.TamanhoId, item.CertificadoId, item.Quantidade,
                        TipoMovimentacao.Devolucao, OrigemMovimentacao.Devolucao, devolucao.Id, "Devolução de EPI", _user.Id, empresaId, ct);
                }
            }
            _db.Devolucoes.Add(devolucao);
            _db.LogsOperacionais.Add(new LogOperacional
            {
                EmpresaId = empresaId.Value, Categoria = "Devoluções", Acao = "RegistrarDevolucao",
                Titulo = $"Devolução registrada para {func.Nome}", Origem = OrigemLog.Usuario, UsuarioId = _user.Id,
                DetalhesJson = JsonSerializer.Serialize(new { devolucaoId = devolucao.Id, itens = devolucao.Itens.Count }), CriadoEmUtc = _dt.UtcNow
            });
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (OperacaoBloqueadaException ex) { await tx.RollbackAsync(ct); _db.ChangeTracker.Clear(); return OperacaoResultado.Falha(ex.Message); }
        catch (DbUpdateConcurrencyException ex) { _log.LogError(ex, "Conflito de concorrência ao salvar devolução (empresa {EmpresaId}).", empresaId.Value); await tx.RollbackAsync(ct); _db.ChangeTracker.Clear(); return OperacaoResultado.Falha("Conflito ao salvar a devolução (concorrência). Tente novamente."); }
        catch (DbUpdateException ex)
        {
            _log.LogError(ex, "Conflito ao salvar devolução (empresa {EmpresaId}). Interno: {Inner}", empresaId.Value, ex.InnerException?.Message);
            await tx.RollbackAsync(ct); _db.ChangeTracker.Clear();
            // BUG-147: conflito por chave de idempotência (duas requisições iguais) devolve a devolução já gravada.
            if (input.ChaveIdempotencia.HasValue)
            {
                var porChave = await _db.Devolucoes.AsNoTracking().FirstOrDefaultAsync(d =>
                    d.EmpresaId == empresaId.Value && d.ChaveIdempotencia == input.ChaveIdempotencia.Value, ct);
                if (porChave != null) return OperacaoResultado.Sucesso(porChave.Id, "Devolução já registrada.");
            }
            return OperacaoResultado.Falha("Conflito ao salvar a devolução (concorrência/deadlock). Tente novamente.");
        }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number is 1205 or 1222) { await tx.RollbackAsync(ct); _db.ChangeTracker.Clear(); return OperacaoResultado.Falha("Operação bloqueada por concorrência. Tente novamente."); }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
        var semEntrada = input.Itens.Where(i => !produtos[i.ProdutoId].PermiteDevolucao).Select(i => produtos[i.ProdutoId].Nome).Distinct().ToList();
        var msg = "Devolução registrada com sucesso.";
        if (semEntrada.Count > 0) msg += $" Sem entrada em estoque (produto não permite devolução): {string.Join(", ", semEntrada)}.";
        // BUG-111: recalcula o tempo de uso após a devolução.
        try { _jobs.AgendarCalculoUso(empresaId.Value); }
        catch (Exception ex) { _log.LogWarning(ex, "Falha ao enfileirar recálculo de uso pós-devolução da empresa {EmpresaId}.", empresaId); }
        return OperacaoResultado.Sucesso(devolucao.Id, msg);
    }

    public async Task<OperacaoResultado> RegistrarTrocaAsync(TrocaInput input, CancellationToken ct = default)
    {
        var empresaId = _tenant.EmpresaId;
        if (empresaId == null) return OperacaoResultado.Falha("Empresa não identificada.");
        // BUG-106 (decisão 25/12/2026): com confirmação obrigatória, a troca pela web é bloqueada
        // (o item novo não pode ser entregue sem face/senha/supervisor). Defesa em profundidade:
        // o controller também barra; aqui nenhum chamador fura a regra.
        if (await _db.ConfiguracoesBiometria.AsNoTracking().AnyAsync(c => c.EmpresaId == empresaId && c.ExigirConfirmacao, ct))
            return OperacaoResultado.Falha("Esta empresa exige confirmação no Ponto de Entrega. A troca pela web está bloqueada.");
        if (input.Itens == null || input.Itens.Count == 0) return OperacaoResultado.Falha("Adicione ao menos um item à troca.");
        if (input.Itens.Any(i => i.Quantidade <= 0)) return OperacaoResultado.Falha("A quantidade deve ser maior que zero.");
        if (input.ChaveIdempotencia.HasValue)
        {
            var existenteTro = await _db.Trocas.AsNoTracking().FirstOrDefaultAsync(t =>
                t.EmpresaId == empresaId.Value && t.ChaveIdempotencia == input.ChaveIdempotencia.Value, ct);
            if (existenteTro != null) return OperacaoResultado.Sucesso(existenteTro.Id, "Troca já registrada.");
        }

        var erros = new List<string>();
        var produtos = new Dictionary<Guid, Produto>();
        foreach (var item in input.Itens)
        {
            var dev = await _db.Produtos.Include(p => p.Tamanhos).Include(p => p.Certificados).FirstOrDefaultAsync(p => p.Id == item.ProdutoDevolvidoId, ct);
            var novo = await _db.Produtos.Include(p => p.Tamanhos).Include(p => p.Certificados).FirstOrDefaultAsync(p => p.Id == item.ProdutoNovoId, ct);
            if (dev == null || novo == null) { erros.Add("Produto não encontrado."); continue; }
            if (dev.Tamanhos.All(t => t.Id != item.TamanhoDevolvidoId)) { erros.Add($"Tamanho devolvido inválido para \"{dev.Nome}\"."); continue; }
            if (novo.Tamanhos.All(t => t.Id != item.TamanhoNovoId)) { erros.Add($"Tamanho novo inválido para \"{novo.Nome}\"."); continue; }
            if (item.CertificadoDevolvidoId.HasValue && !dev.Certificados.Any(c => c.Id == item.CertificadoDevolvidoId))
            { erros.Add($"Certificado devolvido inválido para \"{dev.Nome}\"."); continue; }
            if (item.CertificadoNovoId.HasValue && !novo.Certificados.Any(c => c.Id == item.CertificadoNovoId))
            { erros.Add($"Certificado novo inválido para \"{novo.Nome}\"."); continue; }
            produtos[dev.Id] = dev; produtos[novo.Id] = novo;
        }
        if (erros.Count > 0) return OperacaoResultado.Falha(erros);

        // O item novo da troca passa pelas mesmas regras da retirada:
        // situação do funcionário, R01 (grupo), R05 (bloqueio), R03 (tamanho fixado),
        // R06 (duplicidade), certificado/tamanho e estoque. R02 (reposição de todos os
        // vencidos) fica fora: a troca substitui um item, não é uma retirada completa.
        // BUG-118: a R05 é isentada apenas quando o produto novo é o mesmo que o devolvido
        // (troca por defeito/tamanho) — marca definida aqui, nunca pelo formulário.
        // A autorização R03 (supervisor/senha/motivo) agora também vale para a troca.
        var novoInput = new RetiradaInput
        {
            FuncionarioId = input.FuncionarioId,
            ArmazemId = input.ArmazemId,
            Itens = input.Itens.Select(i => new RetiradaItemInput
            {
                ProdutoId = i.ProdutoNovoId, TamanhoId = i.TamanhoNovoId,
                CertificadoId = i.CertificadoNovoId, Quantidade = i.Quantidade,
                TamanhoAutorizado = i.TamanhoAutorizado, AutorizadoPor = i.AutorizadoPor,
                MotivoAutorizacao = i.MotivoAutorizacao, SupervisorUsuarioId = i.SupervisorUsuarioId,
                SupervisorSenha = i.SupervisorSenha,
                IsencaoR05Troca = i.ProdutoNovoId == i.ProdutoDevolvidoId
            }).ToList()
        };
        var (contexto, falhaValidacao) = await ConstruirValidarAsync(novoInput, validarEstoque: true, ct, validarR02: false);
        if (falhaValidacao != null || contexto == null) return falhaValidacao ?? OperacaoResultado.Falha("Não foi possível validar a troca.");
        var func = contexto.Func;

        var troca = new Troca
        {
            EmpresaId = empresaId.Value, FuncionarioId = func.Id, ArmazemId = input.ArmazemId, Status = StatusRetirada.Entregue,
            DataHora = _dt.UtcNow, Observacao = input.Observacao, UsuarioId = _user.Id, CriadoEmUtc = _dt.UtcNow,
            ChaveIdempotencia = input.ChaveIdempotencia
        };
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            if (!await AppLock.TentarLockAsync(_db, AppLock.RecursoFuncionario(empresaId.Value, func.Id), ct))
            {
                await tx.RollbackAsync(ct);
                return OperacaoResultado.Falha("Não foi possível bloquear as transações deste funcionário. Tente novamente.");
            }

            // BUG-069: locks de saldo em ordem determinística (evita ciclo troca×troca/retirada).
            var recursosTroca = input.Itens
                .SelectMany(i => new[]
                {
                    AppLock.RecursoSaldo(input.ArmazemId, i.ProdutoDevolvidoId, i.TamanhoDevolvidoId, i.CertificadoDevolvidoId),
                    AppLock.RecursoSaldo(input.ArmazemId, i.ProdutoNovoId, i.TamanhoNovoId, i.CertificadoNovoId)
                })
                .Distinct(StringComparer.Ordinal)
                .OrderBy(x => x, StringComparer.Ordinal);
            foreach (var recurso in recursosTroca)
            {
                if (!await AppLock.TentarLockAsync(_db, recurso, ct))
                {
                    await tx.RollbackAsync(ct);
                    return OperacaoResultado.Falha("Não foi possível bloquear os saldos da troca. Tente novamente.");
                }
            }

            var errosR07 = new List<string>();
            // BUG-049: saldo devolvido por (produto, tamanho, CA devolvido) — crédito no CA certo.
            foreach (var grupo in input.Itens.GroupBy(i => new { i.ProdutoDevolvidoId, i.TamanhoDevolvidoId, i.CertificadoDevolvidoId }))
            {
                var dev = produtos[grupo.Key.ProdutoDevolvidoId];
                var disponivel = await QuantidadeDisponivelAsync(func.Id, grupo.Key.ProdutoDevolvidoId, grupo.Key.TamanhoDevolvidoId, grupo.Key.CertificadoDevolvidoId, ct);
                var total = grupo.Sum(i => i.Quantidade);
                if (total > disponivel)
                    errosR07.Add($"Quantidade devolvida de \"{dev.Nome}\" excede a quantidade retirada ({disponivel:0.####}) (R07).");
            }
            if (errosR07.Count > 0)
            {
                await tx.RollbackAsync(ct);
                return OperacaoResultado.Falha(errosR07);
            }

            for (var idx = 0; idx < input.Itens.Count; idx++)
            {
                var item = input.Itens[idx];
                var itemNovo = novoInput.Itens[idx];
                var dev = produtos[item.ProdutoDevolvidoId];
                var novo = produtos[item.ProdutoNovoId];
                var baixou = await _motor.BaixarAsync(input.ArmazemId, novo.Id, item.TamanhoNovoId, item.CertificadoNovoId, item.Quantidade,
                    TipoMovimentacao.TrocaSaida, OrigemMovimentacao.Troca, troca.Id, "Troca - item novo", _user.Id, ct);
                if (!baixou)
                {
                    await tx.RollbackAsync(ct);
                    _db.ChangeTracker.Clear();
                    return OperacaoResultado.Falha($"Estoque insuficiente para \"{novo.Nome}\" (R06).");
                }
                if (dev.PermiteDevolucao)
                {
                    await _motor.EntrarAsync(input.ArmazemId, dev.Id, item.TamanhoDevolvidoId, item.CertificadoDevolvidoId, item.Quantidade,
                        TipoMovimentacao.TrocaEntrada, OrigemMovimentacao.Troca, troca.Id, "Troca - item devolvido", _user.Id, empresaId, ct);
                }
                troca.Itens.Add(new TrocaItem
                {
                    EmpresaId = empresaId.Value, TrocaId = troca.Id,
                    ProdutoDevolvidoId = dev.Id, TamanhoDevolvidoId = item.TamanhoDevolvidoId, CertificadoDevolvidoId = item.CertificadoDevolvidoId,
                    ProdutoNovoId = novo.Id, TamanhoNovoId = item.TamanhoNovoId, CertificadoNovoId = item.CertificadoNovoId,
                    Quantidade = item.Quantidade, TotalUnidades = item.Quantidade * (novo.UnidadesPorEmbalagem ?? 1),
                    // BUG-118: persiste a autorização R03 (mesmo padrão do RetiradaItem); o nome vem
                    // do supervisor autenticado pela validação (itemNovo), nunca do formulário.
                    TamanhoAutorizado = itemNovo.TamanhoAutorizado,
                    AutorizadoPor = itemNovo.TamanhoAutorizado ? itemNovo.AutorizadoPor?.Trim() : null,
                    MotivoAutorizacao = itemNovo.TamanhoAutorizado ? itemNovo.MotivoAutorizacao?.Trim() : null
                });

                // BUG-118: opcionalmente, o novo tamanho passa a ser o fixado do funcionário (R03/R04).
                if (item.FixarTamanho)
                {
                    var fix = func.TamanhosFixados.FirstOrDefault(f => f.ProdutoId == novo.Id);
                    if (fix == null)
                    {
                        fix = new FuncionarioTamanhoFixado
                        {
                            EmpresaId = empresaId.Value, FuncionarioId = func.Id, ProdutoId = novo.Id, RegraBloqueio = 0
                        };
                        func.TamanhosFixados.Add(fix);
                        _db.FuncionarioTamanhosFixados.Add(fix);
                    }
                    fix.TamanhoId = item.TamanhoNovoId;
                    fix.TamanhoSugeridoId = item.TamanhoNovoId;
                    fix.AtualizadoEmUtc = _dt.UtcNow;
                }
            }
            _db.Trocas.Add(troca);
            _db.LogsOperacionais.Add(new LogOperacional
            {
                EmpresaId = empresaId.Value, Categoria = "Trocas", Acao = "RegistrarTroca",
                Titulo = $"Troca registrada para {func.Nome}", Origem = OrigemLog.Usuario, UsuarioId = _user.Id,
                DetalhesJson = JsonSerializer.Serialize(new { trocaId = troca.Id, itens = troca.Itens.Count }), CriadoEmUtc = _dt.UtcNow
            });
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (OperacaoBloqueadaException ex) { await tx.RollbackAsync(ct); _db.ChangeTracker.Clear(); return OperacaoResultado.Falha(ex.Message); }
        catch (DbUpdateConcurrencyException ex) { _log.LogError(ex, "Conflito de concorrência ao salvar troca (empresa {EmpresaId}).", empresaId.Value); await tx.RollbackAsync(ct); _db.ChangeTracker.Clear(); return OperacaoResultado.Falha("Conflito ao salvar a troca (concorrência). Tente novamente."); }
        catch (DbUpdateException ex)
        {
            _log.LogError(ex, "Conflito ao salvar troca (empresa {EmpresaId}). Interno: {Inner}", empresaId.Value, ex.InnerException?.Message);
            await tx.RollbackAsync(ct); _db.ChangeTracker.Clear();
            // BUG-147: conflito por chave de idempotência devolve a troca já gravada (como na retirada).
            if (input.ChaveIdempotencia.HasValue)
            {
                var porChave = await _db.Trocas.AsNoTracking().FirstOrDefaultAsync(t =>
                    t.EmpresaId == empresaId.Value && t.ChaveIdempotencia == input.ChaveIdempotencia.Value, ct);
                if (porChave != null) return OperacaoResultado.Sucesso(porChave.Id, "Troca já registrada.");
            }
            return OperacaoResultado.Falha("Conflito ao salvar a troca (concorrência/deadlock). Tente novamente.");
        }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number is 1205 or 1222) { await tx.RollbackAsync(ct); _db.ChangeTracker.Clear(); return OperacaoResultado.Falha("Operação bloqueada por concorrência. Tente novamente."); }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
        foreach (var item in input.Itens)
        {
            try { await _webhooks.EnviarEstoqueBaixoAsync(empresaId.Value, input.ArmazemId, item.ProdutoNovoId, item.TamanhoNovoId, ct); }
            catch { }
        }
        // BUG-111: recalcula o tempo de uso e agenda o alerta de estoque baixo (como na retirada).
        try
        {
            _jobs.AgendarCalculoUso(empresaId.Value);
            _jobs.AgendarNotificacoes(empresaId.Value, TipoAlerta.EstoqueBaixo);
        }
        catch (Exception ex) { _log.LogWarning(ex, "Falha ao enfileirar tarefas pós-troca da empresa {EmpresaId}.", empresaId); }
        return OperacaoResultado.Sucesso(troca.Id, "Troca registrada com sucesso.");
    }

    public async Task<int> RecalcularTempoUsoAsync(Guid empresaId, CancellationToken ct = default)
    {
        // BUG-112: as leituras do histórico rodam DENTRO da transação, após o applock por
        // empresa — antes liam fora e um snapshot podia nascer desatualizado se uma retirada
        // comitasse no meio do cálculo.
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            if (!await AppLock.TentarLockAsync(_db, $"webepi:tempo-uso:{empresaId:N}", ct))
                throw new InvalidOperationException("Não foi possível bloquear o recálculo de tempo de uso. Tente novamente.");

            var regras = await _db.RegrasNegocio.FirstOrDefaultAsync(r => r.EmpresaId == empresaId, ct) ?? new RegraNegocio();
            var funcionarios = await _db.Funcionarios.Where(f => f.EmpresaId == empresaId && f.Situacao == SituacaoFuncionario.Ativo && f.GrupoId != null)
                .Select(f => new { f.Id, f.GrupoId }).ToListAsync(ct);
            var grupoProdutos = await _db.GrupoProdutos.Where(g => g.EmpresaId == empresaId).ToListAsync(ct);
            var produtos = await _db.Produtos.IgnoreQueryFilters().Where(p => p.EmpresaId == empresaId).Select(p => new { p.Id, p.TempoMaximoUsoDias }).ToListAsync(ct);
            // Histórico completo (sem corte de 6 meses): o período do grupo aceita até 3650 dias,
            // então EPIs de vida longa precisam continuar no snapshot e virar "Vencido" quando aplicável.
            // BUG-055 (D1): troca reinicia o relógio — última entrega = retiradas ∪ trocas (lado novo).
            var ultimasRetiradas = await (
                from r in _db.Retiradas
                join it in _db.RetiradaItens on r.Id equals it.RetiradaId
                where r.EmpresaId == empresaId && r.Status == StatusRetirada.Entregue
                group new { r, it } by new { r.FuncionarioId, it.ProdutoId } into g
                select new { g.Key.FuncionarioId, g.Key.ProdutoId, Ultima = g.Max(x => x.r.DataEntrega) }).ToListAsync(ct);
            var ultimasTrocas = await (
                from t in _db.Trocas
                join ti in _db.TrocaItens on t.Id equals ti.TrocaId
                where t.EmpresaId == empresaId && t.Status == StatusRetirada.Entregue
                group new { t, ti } by new { t.FuncionarioId, ti.ProdutoNovoId } into g
                select new { FuncionarioId = g.Key.FuncionarioId, ProdutoId = g.Key.ProdutoNovoId, Ultima = g.Max(x => x.t.DataHora) }).ToListAsync(ct);
            var todasUltimas = ultimasRetiradas.Select(x => new { x.FuncionarioId, x.ProdutoId, x.Ultima })
                .Concat(ultimasTrocas)
                .GroupBy(x => new { x.FuncionarioId, x.ProdutoId })
                .Select(g => new { g.Key.FuncionarioId, g.Key.ProdutoId, Ultima = g.Max(x => x.Ultima) }).ToList();
            var mapaUltimas = todasUltimas.ToDictionary(x => (x.FuncionarioId, x.ProdutoId), x => x.Ultima);
            var ultimaGeral = todasUltimas.GroupBy(x => x.FuncionarioId).ToDictionary(g => g.Key, g => g.Max(x => x.Ultima));

            var resultado = new List<TempoUsoEpiSnapshot>();
            var agora = _dt.UtcNow;
            var hoje = _dt.Hoje;
            foreach (var func in funcionarios)
            {
                var gpFunc = grupoProdutos.Where(g => g.GrupoId == func.GrupoId).ToList();
                if (gpFunc.Count == 0) continue;
                if (!ultimaGeral.TryGetValue(func.Id, out var ultimaFunc)) continue;
                foreach (var gp in gpFunc)
                {
                    if (!mapaUltimas.TryGetValue((func.Id, gp.ProdutoId), out var ultimaProduto)) continue;
                    var periodo = gp.PeriodoDias > 0 ? gp.PeriodoDias : (produtos.FirstOrDefault(p => p.Id == gp.ProdutoId)?.TempoMaximoUsoDias ?? 30);
                    var vencimento = DateOnly.FromDateTime(_dt.ParaLocal(ultimaProduto).DateTime).AddDays(periodo);
                    var (status, dias) = Regras.CalcularStatusUso(vencimento, hoje, regras.JanelaAvisoVencimentoDias);
                    resultado.Add(new TempoUsoEpiSnapshot
                    {
                        EmpresaId = empresaId, FuncionarioId = func.Id, ProdutoId = gp.ProdutoId, Status = status,
                        DataVencimento = vencimento, DiasRestantes = dias, UltimaRetiradaProdutoEmUtc = ultimaProduto,
                        UltimaRetiradaEmUtc = ultimaFunc, CalculadoEmUtc = agora
                    });
                }
            }

            // BUG-081: delete+insert na mesma transação, serializado por empresa (applock).
            await _db.TempoUsoEpiSnapshots.Where(s => s.EmpresaId == empresaId).ExecuteDeleteAsync(ct);
            _db.TempoUsoEpiSnapshots.AddRange(resultado);
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return resultado.Count;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }
}
