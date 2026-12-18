using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Identity;
using NewWebEpi.Infrastructure.Persistence;

namespace NewWebEpi.Infrastructure.Services;

public sealed class SeedService
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly ITenantContext _tenant;
    private readonly IDateTimeProvider _dt;
    private readonly IConfiguration _cfg;

    public SeedService(AppDbContext db, UserManager<ApplicationUser> users, ITenantContext tenant, IDateTimeProvider dt, IConfiguration cfg)
    { _db = db; _users = users; _tenant = tenant; _dt = dt; _cfg = cfg; }

    public async Task SeedAsync(CancellationToken ct = default)
    {
        _tenant.DefinirBypass(true);
        if (await _db.Empresas.AnyAsync(ct)) return;

        var agora = _dt.UtcNow;
        var ambiente = _cfg["ASPNETCORE_ENVIRONMENT"] ?? "";
        var ehProducao = string.Equals(ambiente, "Production", StringComparison.OrdinalIgnoreCase);
        var incluirDemo = _cfg.GetValue("Seed:IncluirDemo", !ehProducao);
        if (ehProducao && incluirDemo)
            throw new InvalidOperationException("Seed:IncluirDemo=true não é permitido em Production. O seed de produção cria apenas o AdminRC.");

        var adminEmail = (_cfg["Seed:AdminRcEmail"] ?? "admin@adminrc.local").Trim().ToLowerInvariant();

        // ---------- AdminRC ----------
        var adminRc = await _db.Users.FirstOrDefaultAsync(u => u.TipoEscopo == TipoEscopoUsuario.AdminRC
            && u.NormalizedEmail == adminEmail.ToUpperInvariant(), ct);
        if (adminRc == null)
        {
            var senhaAdmin = _cfg["Seed:AdminRcPassword"];
            if (string.IsNullOrWhiteSpace(senhaAdmin))
            {
                if (ehProducao)
                    throw new InvalidOperationException("Defina Seed:AdminRcPassword (env SEED_ADMINRC_PASSWORD) para criar o AdminRC no primeiro deploy de Production.");
                senhaAdmin = "AdminRC@2026!";
            }
            else
            {
                var erroSenha = Regras.ValidarSenhaForte(senhaAdmin);
                if (erroSenha != null)
                    throw new InvalidOperationException("Seed:AdminRcPassword inválida: " + erroSenha);
            }
            adminRc = new ApplicationUser
            {
                Id = Guid.CreateVersion7(), UserName = "RC:" + adminEmail, Email = adminEmail,
                EmailConfirmed = true, NomeExibicao = "Administrador AdminRC", TipoEscopo = TipoEscopoUsuario.AdminRC,
                Ativo = true, Requer2FA = false, CriadoEmUtc = agora
            };
            await CriarUsuarioAsync(adminRc, senhaAdmin);
        }

        if (!incluirDemo) return;

        // ---------- Empresa A ----------
        var empresaA = new Empresa
        {
            Slug = "empresa-a", NomeFantasia = "Indústria Aurora Ltda", RazaoSocial = "Indústria Aurora Ltda",
            Cnpj = "11222333000181", Logradouro = "Av. das Indústrias", Numero = "1200", Bairro = "Distrito Industrial",
            Cidade = "São Paulo", Estado = "SP", Cep = "01310100", Ativo = true, CriadoEmUtc = agora, AtualizadoEmUtc = agora
        };
        _db.Empresas.Add(empresaA);
        var empresaId = empresaA.Id;

        _db.RegrasNegocio.Add(new RegraNegocio
        {
            EmpresaId = empresaId, RetiradaObrigatoria = true, BloqueioTamanhoPorFuncionario = true,
            CapturaAutomaticaTamanhos = true, JanelaAvisoVencimentoDias = 30, EstoqueBaixoPadrao = 10, AtualizadoEmUtc = agora
        });
        _db.ConfiguracoesBiometria.Add(new ConfiguracaoBiometria
        {
            EmpresaId = empresaId, ExigirConfirmacao = false, LimiarSimilaridade = RegrasBiometria.LimiarPadrao,
            ExigirVivacidade = true, PermitirFallbackSenha = false, PermitirFallbackSupervisor = false, AtualizadoEmUtc = agora
        });

        var nivelAdmin = new NivelAcesso
        {
            EmpresaId = empresaId, Nome = "Administrador", Descricao = "Acesso total ao sistema.", TodosSetores = true
        };
        foreach (var ent in Permissoes.Entidades)
            nivelAdmin.Permissoes.Add(new NivelAcessoPermissao { EmpresaId = empresaId, NivelAcessoId = nivelAdmin.Id, Entidade = ent.Chave, Visualizar = true, Editar = true });
        _db.NiveisAcesso.Add(nivelAdmin);

        var nivelSupervisor = new NivelAcesso
        {
            EmpresaId = empresaId, Nome = "Supervisor de Produção", Descricao = "Visualiza todos os módulos; opera transações e funcionários apenas do setor Produção.",
            TodosSetores = false
        };
        foreach (var ent in Permissoes.Entidades)
        {
            var podeEditar = ent.Chave is "funcionarios" or "retiradas" or "devolucoes" or "trocas" or "ponto_entrega";
            nivelSupervisor.Permissoes.Add(new NivelAcessoPermissao { EmpresaId = empresaId, NivelAcessoId = nivelSupervisor.Id, Entidade = ent.Chave, Visualizar = true, Editar = podeEditar });
        }
        _db.NiveisAcesso.Add(nivelSupervisor);

        var adminUser = new ApplicationUser
        {
            Id = Guid.CreateVersion7(), EmpresaId = empresaId, UserName = $"{empresaId:N}:admin", Email = "admin@empresa-a.com.br",
            EmailConfirmed = true, NomeExibicao = "Administrador Aurora", TipoEscopo = TipoEscopoUsuario.Empresa,
            NivelAcessoId = nivelAdmin.Id, Ativo = true, Requer2FA = false, CriadoEmUtc = agora
        };
        await CriarUsuarioAsync(adminUser, "Admin@2026!");

        // Setores / Funções / Centros de custo
        var setorProducao = new Setor { EmpresaId = empresaId, Nome = "Produção" };
        var setorManutencao = new Setor { EmpresaId = empresaId, Nome = "Manutenção" };
        var setorAdministrativo = new Setor { EmpresaId = empresaId, Nome = "Administrativo" };
        var setorAlmoxarifado = new Setor { EmpresaId = empresaId, Nome = "Almoxarifado" };
        _db.Setores.AddRange(setorProducao, setorManutencao, setorAdministrativo, setorAlmoxarifado);

        nivelSupervisor.Setores.Add(new NivelAcessoSetor { EmpresaId = empresaId, NivelAcessoId = nivelSupervisor.Id, SetorId = setorProducao.Id });

        var supervisora = new ApplicationUser
        {
            Id = Guid.CreateVersion7(), EmpresaId = empresaId, UserName = $"{empresaId:N}:supervisora", Email = "supervisora@empresa-a.com.br",
            EmailConfirmed = true, NomeExibicao = "Marina Supervisora", TipoEscopo = TipoEscopoUsuario.Empresa,
            NivelAcessoId = nivelSupervisor.Id, Ativo = true, Requer2FA = false, CriadoEmUtc = agora
        };
        await CriarUsuarioAsync(supervisora, "Super@2026!");

        var funcaoOperador = new Funcao { EmpresaId = empresaId, Nome = "Operador de Máquina" };
        var funcaoSoldador = new Funcao { EmpresaId = empresaId, Nome = "Soldador" };
        var funcaoEletricista = new Funcao { EmpresaId = empresaId, Nome = "Eletricista" };
        var funcaoAuxAdmin = new Funcao { EmpresaId = empresaId, Nome = "Auxiliar Administrativo" };
        var funcaoAlmoxarife = new Funcao { EmpresaId = empresaId, Nome = "Almoxarife" };
        _db.Funcoes.AddRange(funcaoOperador, funcaoSoldador, funcaoEletricista, funcaoAuxAdmin, funcaoAlmoxarife);

        var ccProducao = new CentroCusto { EmpresaId = empresaId, Nome = "Produção", Codigo = "CC-100" };
        var ccManutencao = new CentroCusto { EmpresaId = empresaId, Nome = "Manutenção", Codigo = "CC-200" };
        var ccAdministrativo = new CentroCusto { EmpresaId = empresaId, Nome = "Administrativo", Codigo = "CC-300" };
        _db.CentrosCusto.AddRange(ccProducao, ccManutencao, ccAdministrativo);

        // Produtos / Tamanhos / Certificados
        Produto CriarProduto(string nome, int tempo, bool permite, decimal? minimo, string[] tamanhos, string certNumero, decimal? embalagem = null, string unidade = "UN", int retiradaObrigatoria = 0)
        {
            var p = new Produto
            {
                EmpresaId = empresaId, Nome = nome, TempoMaximoUsoDias = tempo, PermiteDevolucao = permite, EstoqueMinimo = minimo,
                UnidadesPorEmbalagem = embalagem, UnidadeMedida = unidade, RetiradaObrigatoria = retiradaObrigatoria, Ativo = true
            };
            for (var i = 0; i < tamanhos.Length; i++)
                p.Tamanhos.Add(new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = p.Id, Nome = tamanhos[i], Codigo = $"T{(i + 1):00}" });
            p.Certificados.Add(new ProdutoCertificado { EmpresaId = empresaId, ProdutoId = p.Id, Nome = "Certificado de Aprovação", Numero = certNumero, DataValidade = _dt.Hoje.AddYears(2) });
            _db.Produtos.Add(p);
            return p;
        }
        var pCapacete = CriarProduto("Capacete de Segurança Classe B", 730, true, 20, new[] { "Único" }, "CA 31.470", 1);
        var pLuva = CriarProduto("Luva de Vaqueta", 90, true, 10, new[] { "P", "M", "G", "GG" }, "CA 27.894", 1, "PAR");
        var pOculos = CriarProduto("Óculos de Proteção Incolor", 180, true, 25, new[] { "Único" }, "CA 28.512", 1);
        var pProtetor = CriarProduto("Protetor Auricular Plug", 30, false, 10, new[] { "Único" }, "CA 13.692", 1);
        var pBotina = CriarProduto("Botina de Segurança Bico Composite", 365, true, 5, new[] { "38", "39", "40", "41", "42", "43" }, "CA 42.785", 1, "PAR");
        var pMascara = CriarProduto("Máscara Respiratória PFF2", 7, false, 50, new[] { "Único" }, "CA 38.203", 5);
        var pCamisa = CriarProduto("Camisa Refletiva", 180, true, 15, new[] { "P", "M", "G", "GG" }, "CA 41.120", 1);

        // Armazéns e saldos
        var armPortaria = new Armazem { EmpresaId = empresaId, Nome = "Portaria Central", Tipo = TipoArmazem.PontoEntrega };
        var armAlmox = new Armazem { EmpresaId = empresaId, Nome = "Almoxarifado Central", Tipo = TipoArmazem.Estoque };
        _db.Armazens.AddRange(armPortaria, armAlmox);

        var saldos = new Dictionary<(Guid Armazem, Guid Produto, Guid Tamanho), (SaldoEstoque Saldo, decimal Qtd)>();
        void AddSaldo(Armazem armazem, Produto produto, ProdutoTamanho tamanho, decimal qtd)
        {
            var certId = produto.Certificados.FirstOrDefault()?.Id;
            var saldo = new SaldoEstoque
            {
                EmpresaId = empresaId, ArmazemId = armazem.Id, ProdutoId = produto.Id, TamanhoId = tamanho.Id, CertificadoId = certId, Quantidade = qtd
            };
            _db.SaldosEstoque.Add(saldo);
            saldos[(armazem.Id, produto.Id, tamanho.Id)] = (saldo, qtd);
            _db.MovimentacoesEstoque.Add(new MovimentacaoEstoque
            {
                EmpresaId = empresaId, ArmazemId = armazem.Id, ProdutoId = produto.Id, TamanhoId = tamanho.Id, CertificadoId = certId,
                Tipo = TipoMovimentacao.Entrada, Quantidade = qtd, QuantidadeAnterior = 0, QuantidadePosterior = qtd,
                Origem = OrigemMovimentacao.Manual, Motivo = "Carga inicial de estoque", CriadoEmUtc = agora.AddDays(-30)
            });
        }
        ProdutoTamanho Tam(Produto p, string nome) => p.Tamanhos.First(t => t.Nome == nome);

        AddSaldo(armPortaria, pCapacete, Tam(pCapacete, "Único"), 40);
        AddSaldo(armPortaria, pLuva, Tam(pLuva, "P"), 5);
        AddSaldo(armPortaria, pLuva, Tam(pLuva, "M"), 18);
        AddSaldo(armPortaria, pLuva, Tam(pLuva, "G"), 10);
        AddSaldo(armPortaria, pLuva, Tam(pLuva, "GG"), 2);
        AddSaldo(armPortaria, pOculos, Tam(pOculos, "Único"), 65);
        AddSaldo(armPortaria, pProtetor, Tam(pProtetor, "Único"), 8);
        AddSaldo(armPortaria, pBotina, Tam(pBotina, "38"), 6);
        AddSaldo(armPortaria, pBotina, Tam(pBotina, "39"), 10);
        AddSaldo(armPortaria, pBotina, Tam(pBotina, "40"), 12);
        AddSaldo(armPortaria, pBotina, Tam(pBotina, "41"), 8);
        AddSaldo(armPortaria, pBotina, Tam(pBotina, "42"), 4);
        AddSaldo(armPortaria, pBotina, Tam(pBotina, "43"), 3);
        AddSaldo(armPortaria, pMascara, Tam(pMascara, "Único"), 120);
        AddSaldo(armPortaria, pCamisa, Tam(pCamisa, "P"), 20);
        AddSaldo(armPortaria, pCamisa, Tam(pCamisa, "M"), 30);
        AddSaldo(armPortaria, pCamisa, Tam(pCamisa, "G"), 25);
        AddSaldo(armPortaria, pCamisa, Tam(pCamisa, "GG"), 10);
        AddSaldo(armAlmox, pCapacete, Tam(pCapacete, "Único"), 100);
        AddSaldo(armAlmox, pLuva, Tam(pLuva, "M"), 60);
        AddSaldo(armAlmox, pOculos, Tam(pOculos, "Único"), 200);
        AddSaldo(armAlmox, pBotina, Tam(pBotina, "40"), 30);
        AddSaldo(armAlmox, pMascara, Tam(pMascara, "Único"), 500);
        AddSaldo(armAlmox, pProtetor, Tam(pProtetor, "Único"), 100);
        AddSaldo(armAlmox, pCamisa, Tam(pCamisa, "M"), 40);

        // Grupos
        var gOperacionais = new Grupo { EmpresaId = empresaId, Nome = "Operacionais" };
        var gManutencao = new Grupo { EmpresaId = empresaId, Nome = "Manutenção" };
        var gAdministrativo = new Grupo { EmpresaId = empresaId, Nome = "Administrativo" };
        _db.Grupos.AddRange(gOperacionais, gManutencao, gAdministrativo);
        void AddGrupoProduto(Grupo g, Produto p, decimal qtd = 1) =>
            g.Produtos.Add(new GrupoProduto { EmpresaId = empresaId, GrupoId = g.Id, ProdutoId = p.Id, Quantidade = qtd, PeriodoDias = p.TempoMaximoUsoDias });
        AddGrupoProduto(gOperacionais, pCapacete); AddGrupoProduto(gOperacionais, pLuva); AddGrupoProduto(gOperacionais, pOculos);
        AddGrupoProduto(gOperacionais, pProtetor); AddGrupoProduto(gOperacionais, pBotina); AddGrupoProduto(gOperacionais, pMascara);
        AddGrupoProduto(gOperacionais, pCamisa);
        AddGrupoProduto(gManutencao, pCapacete); AddGrupoProduto(gManutencao, pOculos); AddGrupoProduto(gManutencao, pProtetor);
        AddGrupoProduto(gManutencao, pBotina); AddGrupoProduto(gManutencao, pLuva);
        AddGrupoProduto(gAdministrativo, pOculos); AddGrupoProduto(gAdministrativo, pProtetor);

        // Treinamentos
        var tIntegracao = new Treinamento { EmpresaId = empresaId, Nome = "Integração de Segurança", Descricao = "Integração obrigatória de segurança do trabalho para novos colaboradores." };
        var tUsoEpi = new Treinamento { EmpresaId = empresaId, Nome = "Uso Correto de EPI", Descricao = "Orientações sobre conservação, guarda e uso correto dos equipamentos de proteção individual." };
        _db.Treinamentos.AddRange(tIntegracao, tUsoEpi);
        gOperacionais.Treinamentos.Add(new GrupoTreinamento { EmpresaId = empresaId, GrupoId = gOperacionais.Id, TreinamentoId = tIntegracao.Id, Obrigatorio = true, ValidadeDias = 365 });
        gOperacionais.Treinamentos.Add(new GrupoTreinamento { EmpresaId = empresaId, GrupoId = gOperacionais.Id, TreinamentoId = tUsoEpi.Id, Obrigatorio = true, ValidadeDias = 180 });
        gManutencao.Treinamentos.Add(new GrupoTreinamento { EmpresaId = empresaId, GrupoId = gManutencao.Id, TreinamentoId = tUsoEpi.Id, Obrigatorio = true, ValidadeDias = 180 });

        // Funcionários
        Funcionario CriarFunc(string nome, string matricula, Setor setor, Funcao funcao, CentroCusto cc, Grupo grupo, SituacaoFuncionario situacao = SituacaoFuncionario.Ativo, string? admissao = null)
        {
            var f = new Funcionario
            {
                EmpresaId = empresaId, Nome = nome, Matricula = matricula, SetorId = setor.Id, FuncaoId = funcao.Id,
                CentroCustoId = cc.Id, GrupoId = grupo.Id, Situacao = situacao, TipoAcesso = TipoAcessoFuncionario.Funcionario,
                Email = $"{matricula}@empresa-a.com.br",
                DataAdmissao = admissao != null ? DateOnly.Parse(admissao) : _dt.Hoje.AddYears(-2)
            };
            _db.Funcionarios.Add(f);
            return f;
        }
        var fJoao = CriarFunc("João Pedro Silva", "1001", setorProducao, funcaoOperador, ccProducao, gOperacionais, admissao: "2022-03-10");
        var fMaria = CriarFunc("Maria Eduarda Santos", "1002", setorProducao, funcaoSoldador, ccProducao, gOperacionais, admissao: "2021-08-02");
        var fCarlos = CriarFunc("Carlos Eduardo Oliveira", "1003", setorManutencao, funcaoEletricista, ccManutencao, gManutencao, admissao: "2020-01-15");
        var fAna = CriarFunc("Ana Paula Costa", "1004", setorAdministrativo, funcaoAuxAdmin, ccAdministrativo, gAdministrativo, admissao: "2023-05-22");
        var fLucas = CriarFunc("Lucas Gabriel Pereira", "1005", setorAlmoxarifado, funcaoAlmoxarife, ccProducao, gOperacionais, admissao: "2022-11-01");
        _ = CriarFunc("Fernanda Lima", "1006", setorProducao, funcaoOperador, ccProducao, gOperacionais, SituacaoFuncionario.Inativo, "2019-06-12");
        _ = CriarFunc("Roberto Alves", "1007", setorManutencao, funcaoEletricista, ccManutencao, gManutencao, SituacaoFuncionario.Desligado, "2018-02-20");
        var fJuliana = CriarFunc("Juliana Souza", "1008", setorProducao, funcaoOperador, ccProducao, gOperacionais, admissao: "2024-02-05");

        // Regras individuais (R03/R04/R05)
        _db.FuncionarioTamanhosFixados.Add(new FuncionarioTamanhoFixado { EmpresaId = empresaId, FuncionarioId = fMaria.Id, ProdutoId = pLuva.Id, TamanhoId = Tam(pLuva, "M").Id, TamanhoSugeridoId = Tam(pLuva, "M").Id, RegraBloqueio = 1, AtualizadoEmUtc = agora.AddDays(-45) });
        _db.FuncionarioTamanhosFixados.Add(new FuncionarioTamanhoFixado { EmpresaId = empresaId, FuncionarioId = fCarlos.Id, ProdutoId = pBotina.Id, TamanhoId = Tam(pBotina, "41").Id, TamanhoSugeridoId = Tam(pBotina, "41").Id, RegraBloqueio = 1, AtualizadoEmUtc = agora.AddDays(-12) });
        _db.FuncionarioProdutosBloqueados.Add(new FuncionarioProdutoBloqueado { EmpresaId = empresaId, FuncionarioId = fJoao.Id, ProdutoId = pProtetor.Id, Bloqueado = true });

        // Retiradas / Devoluções / Trocas de exemplo
        decimal AjustarSaldo(Armazem armazem, Produto produto, ProdutoTamanho tamanho, decimal delta, TipoMovimentacao tipo, OrigemMovimentacao origem, Guid? origemId, string motivo, DateTimeOffset quando, bool permitirNegativo = false)
        {
            var chave = (armazem.Id, produto.Id, tamanho.Id);
            var certId = produto.Certificados.FirstOrDefault()?.Id;
            if (!saldos.TryGetValue(chave, out var atual))
            {
                var novoSaldo = new SaldoEstoque { EmpresaId = empresaId, ArmazemId = armazem.Id, ProdutoId = produto.Id, TamanhoId = tamanho.Id, CertificadoId = certId, Quantidade = 0 };
                _db.SaldosEstoque.Add(novoSaldo);
                atual = (novoSaldo, 0);
            }
            var anterior = atual.Qtd;
            var posterior = anterior + delta;
            if (!permitirNegativo && posterior < 0) posterior = 0;
            atual.Saldo.Quantidade = posterior;
            saldos[chave] = (atual.Saldo, posterior);
            _db.MovimentacoesEstoque.Add(new MovimentacaoEstoque
            {
                EmpresaId = empresaId, ArmazemId = armazem.Id, ProdutoId = produto.Id, TamanhoId = tamanho.Id, CertificadoId = certId,
                Tipo = tipo, Quantidade = delta, QuantidadeAnterior = anterior, QuantidadePosterior = posterior,
                Origem = origem, OrigemId = origemId, Motivo = motivo, CriadoEmUtc = quando
            });
            return posterior;
        }

        var retiradasSeed = new List<(Retirada Retirada, Dictionary<Guid, Produto> Produtos, Dictionary<Guid, ProdutoTamanho> Tamanhos)>();
        Retirada SeedRetirada(Funcionario func, Armazem armazem, DateTimeOffset quando, (Produto Produto, ProdutoTamanho Tam, decimal Qtd)[] itens,
            string tipoEntrega = "Normal", StatusRetirada status = StatusRetirada.Entregue, StatusEntrega statusEntrega = StatusEntrega.Sucesso,
            OrigemTransacao origem = OrigemTransacao.Web, string? obs = null)
        {
            var r = new Retirada
            {
                EmpresaId = empresaId, FuncionarioId = func.Id, ArmazemId = armazem.Id, Status = status, TipoEntrega = tipoEntrega,
                StatusAprovacao = "Aprovada", Origem = origem, StatusEntrega = statusEntrega, DataEntrega = quando,
                Observacao = obs, UsuarioRegistroId = adminUser.Id, CriadoEmUtc = quando,
                DispositivoApelido = origem == OrigemTransacao.Maquina ? "Portaria 01" : null,
                DispositivoNome = origem == OrigemTransacao.Maquina ? "Máquina Portaria 01" : null,
                AcessoInicial = origem == OrigemTransacao.Maquina ? "OK" : null,
                AcessoConfirmacao = origem == OrigemTransacao.Maquina ? "OK" : null,
                ModoEntrega = origem == OrigemTransacao.Maquina ? "Automático" : "Manual"
            };
            var prods = new Dictionary<Guid, Produto>();
            var tams = new Dictionary<Guid, ProdutoTamanho>();
            foreach (var (produto, tam, qtd) in itens)
            {
                prods[produto.Id] = produto; tams[tam.Id] = tam;
                if (status == StatusRetirada.Entregue)
                {
                    AjustarSaldo(armazem, produto, tam, -qtd, TipoMovimentacao.Saida, OrigemMovimentacao.Retirada, r.Id, "Retirada de EPI", quando);
                }
                r.Itens.Add(new RetiradaItem
                {
                    EmpresaId = empresaId, RetiradaId = r.Id, ProdutoId = produto.Id, TamanhoId = tam.Id,
                    CertificadoId = produto.Certificados.FirstOrDefault()?.Id,
                    Quantidade = qtd, TotalUnidades = qtd * (produto.UnidadesPorEmbalagem ?? 1), TempoMaxUsoDias = produto.TempoMaximoUsoDias,
                    CodigoTamanho = tam.Codigo, CaNumero = produto.Certificados.FirstOrDefault()?.Numero
                });
            }
            _db.Retiradas.Add(r);
            retiradasSeed.Add((r, prods, tams));
            return r;
        }

        var rJoaoLuva = SeedRetirada(fJoao, armPortaria, agora.AddDays(-100), new[] { (pLuva, Tam(pLuva, "M"), 1m) });
        var rCarlosProtetor = SeedRetirada(fCarlos, armPortaria, agora.AddDays(-95), new[] { (pProtetor, Tam(pProtetor, "Único"), 1m) });
        var rMariaOculos = SeedRetirada(fMaria, armPortaria, agora.AddDays(-190), new[] { (pOculos, Tam(pOculos, "Único"), 1m) });
        var rMariaLuva = SeedRetirada(fMaria, armPortaria, agora.AddDays(-45), new[] { (pLuva, Tam(pLuva, "M"), 1m) });
        var rJoaoCapacete = SeedRetirada(fJoao, armPortaria, agora.AddDays(-20), new[] { (pCapacete, Tam(pCapacete, "Único"), 1m) });
        var rCarlosBotina = SeedRetirada(fCarlos, armPortaria, agora.AddDays(-12), new[] { (pBotina, Tam(pBotina, "41"), 1m) });
        var rLucasLuva = SeedRetirada(fLucas, armPortaria, agora.AddDays(-10), new[] { (pLuva, Tam(pLuva, "G"), 1m) });
        var rAnaLuva = SeedRetirada(fAna, armPortaria, agora.AddDays(-8), new[] { (pOculos, Tam(pOculos, "Único"), 1m) });
        var rMariaProtetor = SeedRetirada(fMaria, armPortaria, agora.AddDays(-5), new[] { (pProtetor, Tam(pProtetor, "Único"), 1m) });
        var rJoaoOculos = SeedRetirada(fJoao, armPortaria, agora.AddDays(-3), new[] { (pOculos, Tam(pOculos, "Único"), 1m) });
        var rLucasCamisa = SeedRetirada(fLucas, armPortaria, agora.AddDays(-1), new[] { (pCamisa, Tam(pCamisa, "M"), 1m) });
        var rJulianaCapacete = SeedRetirada(fJuliana, armPortaria, agora.AddDays(-1), new[] { (pCapacete, Tam(pCapacete, "Único"), 1m) });
        var rMariaLuvaG = SeedRetirada(fMaria, armPortaria, agora.AddHours(-2), new[] { (pLuva, Tam(pLuva, "G"), 1m) });
        SeedRetirada(fMaria, armPortaria, agora.AddDays(-2), new[] { (pLuva, Tam(pLuva, "P"), 1m) }, status: StatusRetirada.Cancelada, statusEntrega: StatusEntrega.Falha, origem: OrigemTransacao.Maquina, obs: "Falha de comunicação com o dispositivo.");
        SeedRetirada(fJoao, armPortaria, agora.AddDays(-6), new[] { (pMascara, Tam(pMascara, "Único"), 1m) }, tipoEntrega: "Emergencial");

        // Devolução (Maria devolveu 1 Luva M da retirada de 45 dias)
        var dev = new Devolucao
        {
            EmpresaId = empresaId, FuncionarioId = fMaria.Id, ArmazemId = armPortaria.Id, Status = StatusRetirada.Entregue,
            Origem = OrigemTransacao.Web, DataHora = agora.AddDays(-4), Observacao = "Devolução de item sem uso.", UsuarioId = adminUser.Id, CriadoEmUtc = agora.AddDays(-4)
        };
        var itemMariaLuva = rMariaLuva.Itens.First();
        dev.Itens.Add(new DevolucaoItem
        {
            EmpresaId = empresaId, DevolucaoId = dev.Id, RetiradaItemId = itemMariaLuva.Id, ProdutoId = pLuva.Id,
            TamanhoId = Tam(pLuva, "M").Id, CertificadoId = pLuva.Certificados.FirstOrDefault()?.Id, Quantidade = 1, TotalUnidades = 1
        });
        _db.Devolucoes.Add(dev);
        AjustarSaldo(armPortaria, pLuva, Tam(pLuva, "M"), 1, TipoMovimentacao.Devolucao, OrigemMovimentacao.Devolucao, dev.Id, "Devolução de EPI", dev.DataHora);

        // Troca (Carlos: Botina 41 → Botina 42)
        var troca = new Troca
        {
            EmpresaId = empresaId, FuncionarioId = fCarlos.Id, ArmazemId = armPortaria.Id, Status = StatusRetirada.Entregue,
            DataHora = agora.AddDays(-2), Observacao = "Troca por numeração incorreta.", UsuarioId = adminUser.Id, CriadoEmUtc = agora.AddDays(-2)
        };
        troca.Itens.Add(new TrocaItem
        {
            EmpresaId = empresaId, TrocaId = troca.Id, ProdutoDevolvidoId = pBotina.Id, TamanhoDevolvidoId = Tam(pBotina, "41").Id,
            CertificadoDevolvidoId = pBotina.Certificados.FirstOrDefault()?.Id,
            ProdutoNovoId = pBotina.Id, TamanhoNovoId = Tam(pBotina, "42").Id, CertificadoNovoId = pBotina.Certificados.FirstOrDefault()?.Id, Quantidade = 1, TotalUnidades = 1
        });
        _db.Trocas.Add(troca);
        AjustarSaldo(armPortaria, pBotina, Tam(pBotina, "41"), 1, TipoMovimentacao.TrocaEntrada, OrigemMovimentacao.Troca, troca.Id, "Troca - item devolvido", troca.DataHora);
        AjustarSaldo(armPortaria, pBotina, Tam(pBotina, "42"), -1, TipoMovimentacao.TrocaSaida, OrigemMovimentacao.Troca, troca.Id, "Troca - item novo", troca.DataHora);

        // Treinamento registros
        _db.TreinamentoRegistros.AddRange(
            new TreinamentoRegistro { EmpresaId = empresaId, TreinamentoId = tIntegracao.Id, FuncionarioId = fJoao.Id, Status = StatusRegistroTreinamento.Concluido, Origem = OrigemTreinamento.Web, DataHora = agora.AddDays(-20), DuracaoSegundos = 1800, CriadoPorUsuarioId = adminUser.Id },
            new TreinamentoRegistro { EmpresaId = empresaId, TreinamentoId = tIntegracao.Id, FuncionarioId = fMaria.Id, Status = StatusRegistroTreinamento.Concluido, Origem = OrigemTreinamento.Web, DataHora = agora.AddDays(-15), DuracaoSegundos = 1800, CriadoPorUsuarioId = adminUser.Id },
            new TreinamentoRegistro { EmpresaId = empresaId, TreinamentoId = tUsoEpi.Id, FuncionarioId = fJoao.Id, Status = StatusRegistroTreinamento.Concluido, Origem = OrigemTreinamento.Web, DataHora = agora.AddDays(-5), DuracaoSegundos = 900, CriadoPorUsuarioId = adminUser.Id },
            new TreinamentoRegistro { EmpresaId = empresaId, TreinamentoId = tUsoEpi.Id, FuncionarioId = fCarlos.Id, Status = StatusRegistroTreinamento.Concluido, Origem = OrigemTreinamento.Maquina, DataHora = agora.AddDays(-9), DuracaoSegundos = 900 },
            new TreinamentoRegistro { EmpresaId = empresaId, TreinamentoId = tIntegracao.Id, FuncionarioId = fAna.Id, Status = StatusRegistroTreinamento.Pendente, Origem = OrigemTreinamento.Web, DataHora = agora.AddDays(-1), DuracaoSegundos = 0 }
        );

        // Máquinas e canais
        var maq1 = new Maquina
        {
            EmpresaId = empresaId, Nome = "Máquina Portaria 01", Codigo = "0001", VersaoApp = "2.4.1", Status = StatusMaquina.Online,
            UltimaSincronizacaoEmUtc = agora.AddHours(-1), EnviosPendentes = 0, Saude = 98, UltimoHealthCheckEmUtc = agora.AddMinutes(-3),
            ConfiguracaoJson = "{\"modo\":\"retirada\",\"timeoutSegundos\":60,\"impressora\":\"Termica 80mm\",\"permiteSemCadastro\":false}"
        };
        maq1.Canais.Add(new MaquinaCanal { EmpresaId = empresaId, MaquinaId = maq1.Id, NumeroCanal = 1, ProdutoId = pCapacete.Id, TamanhoId = Tam(pCapacete, "Único").Id, Quantidade = 1, Ativo = true });
        maq1.Canais.Add(new MaquinaCanal { EmpresaId = empresaId, MaquinaId = maq1.Id, NumeroCanal = 2, ProdutoId = pLuva.Id, TamanhoId = Tam(pLuva, "M").Id, Quantidade = 1, Ativo = true });
        maq1.Canais.Add(new MaquinaCanal { EmpresaId = empresaId, MaquinaId = maq1.Id, NumeroCanal = 3, ProdutoId = pOculos.Id, TamanhoId = Tam(pOculos, "Único").Id, Quantidade = 1, Ativo = true });
        var maq2 = new Maquina
        {
            EmpresaId = empresaId, Nome = "Máquina Almoxarifado 02", Codigo = "0002", VersaoApp = "2.3.9", Status = StatusMaquina.Offline,
            UltimaSincronizacaoEmUtc = agora.AddDays(-3), EnviosPendentes = 4, Saude = 62, UltimoHealthCheckEmUtc = agora.AddDays(-3),
            ConfiguracaoJson = "{\"modo\":\"retirada\",\"timeoutSegundos\":45,\"impressora\":\"Nenhuma\",\"permiteSemCadastro\":false}"
        };
        maq2.Canais.Add(new MaquinaCanal { EmpresaId = empresaId, MaquinaId = maq2.Id, NumeroCanal = 1, ProdutoId = pBotina.Id, TamanhoId = Tam(pBotina, "42").Id, Quantidade = 1, Ativo = true });
        _db.Maquinas.AddRange(maq1, maq2);

        _db.LogsOperacionais.AddRange(
            new LogOperacional { EmpresaId = empresaId, MaquinaId = maq1.Id, Categoria = "Sincronização", Acao = "Sincronizar", Titulo = "Sincronização concluída", Descricao = "Cadastros atualizados com sucesso.", Origem = OrigemLog.Maquina, CriadoEmUtc = agora.AddHours(-1) },
            new LogOperacional { EmpresaId = empresaId, MaquinaId = maq1.Id, Categoria = "Retiradas", Acao = "RegistrarRetirada", Titulo = "Retirada registrada pela máquina", Descricao = "Maria Eduarda Santos retirou Luva de Vaqueta (G).", Origem = OrigemLog.Maquina, CriadoEmUtc = agora.AddHours(-2) },
            new LogOperacional { EmpresaId = empresaId, MaquinaId = maq2.Id, Categoria = "Conectividade", Acao = "Offline", Titulo = "Dispositivo ficou offline", Descricao = "Sem heartbeat há mais de 24 horas.", Origem = OrigemLog.Sistema, CriadoEmUtc = agora.AddDays(-3) },
            new LogOperacional { EmpresaId = empresaId, MaquinaId = maq2.Id, Categoria = "Sincronização", Acao = "Erro", Titulo = "Falha ao sincronizar cadastros", Descricao = "Timeout ao conectar com o servidor.", Origem = OrigemLog.Sistema, CriadoEmUtc = agora.AddDays(-3).AddMinutes(5) }
        );

        // Modelo de ficha padrão
        var modelo = new ModeloFicha
        {
            EmpresaId = empresaId, Nome = "Modelo Padrão", Titulo = "Ficha de Controle de EPI", Padrao = true,
            Pagina = "A4", Orientacao = "Portrait", MargemSuperior = 36, MargemInferior = 36, MargemLateral = 36,
            CorPrimaria = "#127a3c", CorSecundaria = "#10273d", Fonte = "Arial"
        };
        modelo.Secoes.Add(new ModeloFichaSecao { EmpresaId = empresaId, ModeloId = modelo.Id, Ordem = 1, Tipo = TipoSecaoFicha.Cabecalho, OpcoesJson = "{\"titulo\":\"Ficha de Controle de EPI\",\"mostrarLogo\":true,\"mostrarCodigo\":true}" });
        modelo.Secoes.Add(new ModeloFichaSecao { EmpresaId = empresaId, ModeloId = modelo.Id, Ordem = 2, Tipo = TipoSecaoFicha.DadosFuncionario, OpcoesJson = "{\"campos\":[\"nome\",\"matricula\",\"funcao\",\"setor\",\"centro_custo\",\"data_admissao\",\"centro_custo2\",\"grupo\"]}" });
        modelo.Secoes.Add(new ModeloFichaSecao { EmpresaId = empresaId, ModeloId = modelo.Id, Ordem = 3, Tipo = TipoSecaoFicha.TabelaTransacoes, OpcoesJson = "{\"colunas\":[\"produto\",\"codigo\",\"tamanho\",\"certificado\",\"data\",\"tempo_max\",\"local\",\"autorizacao\",\"qtd\",\"total\",\"status\",\"observacao\"],\"tipos\":[\"retirada\",\"devolucao\",\"troca\"],\"agrupado\":false,\"ordenacao\":\"data_desc\",\"mostrarHorario\":true,\"mostrarRotulos\":true}" });
        modelo.Secoes.Add(new ModeloFichaSecao { EmpresaId = empresaId, ModeloId = modelo.Id, Ordem = 4, Tipo = TipoSecaoFicha.Assinatura, OpcoesJson = "{\"assinantes\":[\"funcionario\",\"supervisor\"],\"rotuloFuncionario\":\"Assinatura do Funcionário\",\"rotuloSupervisor\":\"Assinatura do Supervisor\",\"mostrarData\":true,\"novaPagina\":false}" });
        _db.ModelosFicha.Add(modelo);

        // Alertas de notificação
        var alertaEstoque = new AlertaNotificacao { EmpresaId = empresaId, Nome = "Estoque baixo - itens críticos", Tipo = TipoAlerta.EstoqueBaixo, Ativo = true };
        alertaEstoque.Produtos.Add(new AlertaNotificacaoProduto { EmpresaId = empresaId, AlertaId = alertaEstoque.Id, ProdutoId = pLuva.Id });
        alertaEstoque.Produtos.Add(new AlertaNotificacaoProduto { EmpresaId = empresaId, AlertaId = alertaEstoque.Id, ProdutoId = pProtetor.Id });
        alertaEstoque.Destinatarios.Add(new AlertaNotificacaoDestinatario { EmpresaId = empresaId, AlertaId = alertaEstoque.Id, Email = "supervisor@empresa-a.com.br" });
        alertaEstoque.Destinatarios.Add(new AlertaNotificacaoDestinatario { EmpresaId = empresaId, AlertaId = alertaEstoque.Id, Email = "admin@empresa-a.com.br" });
        var alertaOffline = new AlertaNotificacao { EmpresaId = empresaId, Nome = "Dispositivos offline", Tipo = TipoAlerta.DispositivoOffline, Ativo = true };
        alertaOffline.Destinatarios.Add(new AlertaNotificacaoDestinatario { EmpresaId = empresaId, AlertaId = alertaOffline.Id, Email = "admin@empresa-a.com.br" });
        var alertaTempo = new AlertaNotificacao { EmpresaId = empresaId, Nome = "Tempo máximo de uso", Tipo = TipoAlerta.TempoMaximoUso, Ativo = true };
        alertaTempo.Destinatarios.Add(new AlertaNotificacaoDestinatario { EmpresaId = empresaId, AlertaId = alertaTempo.Id, Email = "supervisor@empresa-a.com.br" });
        _db.AlertasNotificacao.AddRange(alertaEstoque, alertaOffline, alertaTempo);

        // ---------- Empresa B (isolamento multi-tenant) ----------
        var empresaB = new Empresa
        {
            Slug = "empresa-b", NomeFantasia = "Comércio Beta ME", RazaoSocial = "Comércio Beta ME", Cnpj = "11444777000161",
            Logradouro = "Rua Comercial", Numero = "50", Bairro = "Centro", Cidade = "Campinas", Estado = "SP", Cep = "13010100", Ativo = true
        };
        _db.Empresas.Add(empresaB);
        var empresaIdB = empresaB.Id;
        _db.RegrasNegocio.Add(new RegraNegocio { EmpresaId = empresaIdB, RetiradaObrigatoria = false, BloqueioTamanhoPorFuncionario = true, CapturaAutomaticaTamanhos = false, JanelaAvisoVencimentoDias = 15, EstoqueBaixoPadrao = 5 });
        _db.ConfiguracoesBiometria.Add(new ConfiguracaoBiometria
        {
            EmpresaId = empresaIdB, ExigirConfirmacao = false, LimiarSimilaridade = RegrasBiometria.LimiarPadrao,
            ExigirVivacidade = true, PermitirFallbackSenha = false, PermitirFallbackSupervisor = false, AtualizadoEmUtc = agora
        });
        var nivelB = new NivelAcesso { EmpresaId = empresaIdB, Nome = "Administrador", Descricao = "Acesso total.", TodosSetores = true };
        foreach (var ent in Permissoes.Entidades)
            nivelB.Permissoes.Add(new NivelAcessoPermissao { EmpresaId = empresaIdB, NivelAcessoId = nivelB.Id, Entidade = ent.Chave, Visualizar = true, Editar = true });
        _db.NiveisAcesso.Add(nivelB);
        var adminB = new ApplicationUser
        {
            Id = Guid.CreateVersion7(), EmpresaId = empresaIdB, UserName = $"{empresaIdB:N}:admin", Email = "admin@empresa-b.com.br",
            EmailConfirmed = true, NomeExibicao = "Administrador Beta", TipoEscopo = TipoEscopoUsuario.Empresa,
            NivelAcessoId = nivelB.Id, Ativo = true, CriadoEmUtc = agora
        };
        await CriarUsuarioAsync(adminB, "Admin@2026!");
        var setorB = new Setor { EmpresaId = empresaIdB, Nome = "Geral" };
        var funcaoB = new Funcao { EmpresaId = empresaIdB, Nome = "Colaborador" };
        var ccB = new CentroCusto { EmpresaId = empresaIdB, Nome = "Geral", Codigo = "CC-001" };
        _db.Setores.Add(setorB); _db.Funcoes.Add(funcaoB); _db.CentrosCusto.Add(ccB);
        var produtoB = new Produto { EmpresaId = empresaIdB, Nome = "Luva de Proteção Beta", TempoMaximoUsoDias = 60, PermiteDevolucao = true, EstoqueMinimo = 5 };
        produtoB.Tamanhos.Add(new ProdutoTamanho { EmpresaId = empresaIdB, ProdutoId = produtoB.Id, Nome = "Único", Codigo = "U1" });
        produtoB.Certificados.Add(new ProdutoCertificado { EmpresaId = empresaIdB, ProdutoId = produtoB.Id, Nome = "CA", Numero = "CA 99.999" });
        _db.Produtos.Add(produtoB);
        var armazemB = new Armazem { EmpresaId = empresaIdB, Nome = "Estoque Beta", Tipo = TipoArmazem.Estoque };
        _db.Armazens.Add(armazemB);
        _db.SaldosEstoque.Add(new SaldoEstoque { EmpresaId = empresaIdB, ArmazemId = armazemB.Id, ProdutoId = produtoB.Id, TamanhoId = produtoB.Tamanhos[0].Id, CertificadoId = produtoB.Certificados[0].Id, Quantidade = 50 });
        _db.MovimentacoesEstoque.Add(new MovimentacaoEstoque { EmpresaId = empresaIdB, ArmazemId = armazemB.Id, ProdutoId = produtoB.Id, TamanhoId = produtoB.Tamanhos[0].Id, CertificadoId = produtoB.Certificados[0].Id, Tipo = TipoMovimentacao.Entrada, Quantidade = 50, QuantidadeAnterior = 0, QuantidadePosterior = 50, Origem = OrigemMovimentacao.Manual, Motivo = "Carga inicial", CriadoEmUtc = agora.AddDays(-30) });
        var grupoB = new Grupo { EmpresaId = empresaIdB, Nome = "Padrão" };
        grupoB.Produtos.Add(new GrupoProduto { EmpresaId = empresaIdB, GrupoId = grupoB.Id, ProdutoId = produtoB.Id, Quantidade = 1, PeriodoDias = 60 });
        _db.Grupos.Add(grupoB);
        var funcB = new Funcionario { EmpresaId = empresaIdB, Nome = "Pedro Beta", Matricula = "B-001", Situacao = SituacaoFuncionario.Ativo, SetorId = setorB.Id, FuncaoId = funcaoB.Id, CentroCustoId = ccB.Id, GrupoId = grupoB.Id };
        _db.Funcionarios.Add(funcB);
        var modeloB = new ModeloFicha { EmpresaId = empresaIdB, Nome = "Padrão Beta", Titulo = "Ficha de EPI", Padrao = true, CorPrimaria = "#0b6f9e" };
        modeloB.Secoes.Add(new ModeloFichaSecao { EmpresaId = empresaIdB, ModeloId = modeloB.Id, Ordem = 1, Tipo = TipoSecaoFicha.Cabecalho, OpcoesJson = "{\"titulo\":\"Ficha de EPI\",\"mostrarLogo\":false,\"mostrarCodigo\":true}" });
        modeloB.Secoes.Add(new ModeloFichaSecao { EmpresaId = empresaIdB, ModeloId = modeloB.Id, Ordem = 2, Tipo = TipoSecaoFicha.DadosFuncionario, OpcoesJson = "{\"campos\":[\"nome\",\"matricula\",\"setor\",\"funcao\"]}" });
        modeloB.Secoes.Add(new ModeloFichaSecao { EmpresaId = empresaIdB, ModeloId = modeloB.Id, Ordem = 3, Tipo = TipoSecaoFicha.TabelaTransacoes, OpcoesJson = "{\"colunas\":[\"produto\",\"tamanho\",\"data\",\"qtd\",\"status\"],\"tipos\":[\"retirada\",\"devolucao\",\"troca\"]}" });
        modeloB.Secoes.Add(new ModeloFichaSecao { EmpresaId = empresaIdB, ModeloId = modeloB.Id, Ordem = 4, Tipo = TipoSecaoFicha.Assinatura, OpcoesJson = "{\"assinantes\":[\"funcionario\",\"supervisor\"]}" });
        _db.ModelosFicha.Add(modeloB);

        await _db.SaveChangesAsync(ct);

        // Recálculo inicial do tempo de uso
        var hoje = _dt.Hoje;
        // (snapshots são gerados pelo job/Comando Recalcular; aqui apenas garantimos dados consistentes)
    }

    private async Task CriarUsuarioAsync(ApplicationUser user, string senha)
    {
        var result = await _users.CreateAsync(user, senha);
        if (!result.Succeeded)
            throw new InvalidOperationException("Falha ao criar usuário de seed: " + string.Join("; ", result.Errors.Select(e => e.Description)));
    }
}
