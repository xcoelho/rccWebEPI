# Análise de código — rccWebEPI

**Repositório:** https://github.com/xcoelho/rccWebEPI  
**Commit analisado:** `8b45ae8b29faac036f9f453bada3e92de9d169fa`  
**Data da análise:** 18/12/2026  
**Escopo:** revisão estática dos módulos de autenticação, autorização, multiempresa/RLS, estoque, transações, Ponto de Entrega, biometria, fichas/PDF, API, exportação/importação, webhooks, auditoria, jobs e deploy; execução das verificações possíveis no ambiente.

## 1. Conclusão executiva

O sistema está **bem estruturado e compila**, e os testes unitários disponíveis passaram. Foram encontrados, porém, **problemas confirmados de segurança e consistência**. Portanto, não é correto afirmar que todas as funcionalidades estão “sem nenhum bug ou inconsistência”.

Os achados mais relevantes são:

1. **XSS armazenado** na montagem das opções de tamanho/certificado de produtos.
2. Uso da conta privilegiada **`sa` do SQL Server no compose de produção**.
3. Possível **injeção de fórmulas em exportações CSV**.
4. **SSRF** na execução de webhooks.
5. **Duplicidade de auditoria** em operações já registradas automaticamente pelo interceptor.
6. Recálculo de tempo de uso **sem transação e suscetível a concorrência**.
7. Tokens de redefinição/convite **não revogam links anteriores e não são consumidos atomicamente**.
8. Falhas de e-mail e de manutenção por empresa **silenciosas**.

Nenhum código do repositório foi alterado. Este relatório descreve achados e recomendações, não aplica correções.

## 2. Verificações executadas

| Verificação | Resultado |
|---|---|
| `dotnet restore NewWebEpi.slnx --disable-parallel` | PASSOU |
| `dotnet build NewWebEpi.slnx -c Release --no-restore` | PASSOU — **0 erros, 15 avisos** |
| Testes unitários | **146/146 PASS** |
| Teste JavaScript de câmera/service worker | **26/26 PASS** |
| Verificação de pacotes vulneráveis NuGet, incluindo transitivos | Nenhum pacote vulnerável encontrado |
| `dotnet-ef migrations has-pending-model-changes` | PASSOU — nenhuma alteração pendente de migração |
| Sintaxe JavaScript, Python e shell | PASSOU |
| Testes de integração com SQL Server/Testcontainers | **NÃO EXECUTADOS** — Docker não está disponível no ambiente |
| E2E completos com stack e Playwright | **NÃO EXECUTADOS** — dependem da stack completa/Docker |

**Limitação importante:** os resultados acima não substituem a execução da suíte de integração e dos E2E em CI ou em um ambiente com SQL Server real, Caddy, Hangfire e motor facial.

## 3. Achados confirmados

### F-01 — Alta — XSS armazenado nas opções de produto

**Evidência**

- `src/NewWebEpi.Web/wwwroot/js/app.js:218`
- `src/NewWebEpi.Web/wwwroot/js/app.js:224`
- Dados originados em `src/NewWebEpi.Web/Views/Trocas/Nova.cshtml:3-8`
- Também utilizado por formulários de movimentações e máquinas.

O JavaScript monta HTML com `innerHTML` sem escapar nomes de tamanhos, códigos ou números de certificado:

```js
tamanhoSel.innerHTML = ... `${t.nome}${t.codigo ? ' — ' + t.codigo : ''}` ...
certSel.innerHTML = ... `${c.numero}` ...
```

Esses valores são persistidos a partir dos cadastos/importações de produtos. `JsonSerializer.Serialize` escapa `<` no JSON, mas `JSON.parse` recupera o caractere e `innerHTML` o interpreta como HTML.

**Impacto**

Um usuário com permissão de editar produtos pode armazenar um payload que será executado no navegador de outros usuários ao selecionar esse produto. A CSP atual permite `script-src 'unsafe-inline'`, portanto handlers inline não são bloqueados. O impacto pode incluir ações como a vítima, acesso a dados da sessão e roubo do token antiforgery presente nas páginas.

**Reprodução conceitual**

1. Cadastrar um tamanho ou certificado com conteúdo como `</option><img src=x onerror="...">`.
2. Abrir uma tela que use `produtos-data`, como `/trocas/nova`.
3. Selecionar o produto afetado.
4. O valor é interpretado como HTML.

**Recomendação**

- Construir as opções com `document.createElement('option')`/`new Option()` e `textContent`.
- Alternativamente, aplicar escape HTML antes de qualquer `innerHTML`.
- Adicionar teste de regressão com payload contendo `<`, `>`, `"` e `'`.
- Remover `unsafe-inline` da CSP quando os scripts inline tiverem sido migrados para nonces/hashes.

---

### F-02 — Alta em produção — Aplicação conecta ao SQL Server como `sa`

**Evidência**

- `deploy/docker-compose.prod.yml:11`

```yaml
ConnectionStrings__Default: "Server=mssql,1433;Database=...;User Id=sa;Password=...;TrustServerCertificate=True;Encrypt=False;..."
```

O próprio arquivo reconhece a pendência nas linhas 4–5 e referencia o script de criação de logins dedicados.

**Impacto**

Uma vulnerabilidade na aplicação pode comprometer toda a instância SQL Server, não apenas o banco da aplicação. Isso aumenta o raio de explosão de falhas, injeções ou roubo de credenciais.

**Recomendação**

- Usar logins distintos para migração e execução, com permissões mínimas.
- Retirar `sa` do caminho de execução da aplicação.
- Habilitar TLS na conexão SQL quando a infraestrutura permitir e evitar `Encrypt=False` em produção.
- Validar o script `deploy/scripts/criar-login-aplicacao.sh` e documentar a troca como etapa obrigatória de deploy.

---

### F-03 — Média — Injeção de fórmulas em CSV exportado

**Evidência**

- `src/NewWebEpi.Infrastructure/Services/ExportImportEmail.cs:72-109`

`CsvCampo` apenas protege separador, aspas e quebras de linha. Não neutraliza células textuais que começam com `=`, `+`, `-` ou `@`.

**Impacto**

Campos controlados por usuários, como nomes de produtos, funcionários ou certificados, podem ser exportados como fórmulas. Ao abrir o CSV em Excel ou outro spreadsheet, a fórmula pode ser executada, causando exfiltração de dados, links maliciosos ou outros efeitos indesejados.

**Recomendação**

- Neutralizar strings potencialmente perigosas, por exemplo prefixando apostrofo ou tabulação conforme a política de exportação.
- Não aplicar a regra a números já tipados, como valores negativos legítimos.
- Adicionar testes para `=1+1`, `+cmd`, `-2+3`, `@SUM(...)` e conteúdo com espaços iniciais.

---

### F-04 — Média — SSRF na entrega de webhooks

**Evidência**

- `src/NewWebEpi.Web/Controllers/ConfigControllers.cs:719-732`
- `src/NewWebEpi.Infrastructure/Services/NotificacaoService.cs:134-149`

O cadastro valida somente se a URL é absoluta e começa com `http` ou `https`. O executor cria um `HttpClient` e envia a requisição sem validar o destino. Por padrão, redirecionamentos também são seguidos.

**Impacto**

Um usuário com permissão de integração pode fazer o servidor acessar serviços internos, loopback, link-local ou endpoints de metadados. Embora a resposta não seja devolvida integralmente, o status HTTP é registrado, caracterizando SSRF cego e permitindo varredura/acionamento de serviços internos.

**Recomendação**

- Validar o hostname e os endereços resolvidos.
- Bloquear loopback, redes privadas, link-local, multicast e ranges de metadados.
- Revalidar cada redirecionamento ou desabilitá-los.
- Aplicar allowlist de destinos e política de egress na rede.

---

### F-05 — Média — Auditoria duplicada em operações de negócio

**Evidência**

- `src/NewWebEpi.Infrastructure/Persistence/Interceptors.cs:92-122` gera auditoria automática para entidades `ITenantEntity`.
- `src/NewWebEpi.Web/Controllers/TransacoesControllers.cs:182-185` registra manualmente a retirada.
- `src/NewWebEpi.Web/Controllers/TransacoesControllers.cs:365-368` registra manualmente a devolução.
- O mesmo padrão aparece em trocas e diversos CRUDs.

**Impacto**

Uma única operação pode gerar dois `AuditLog`s para a mesma entidade/ação: um automático, com snapshot, e outro manual. Isso polui a trilha de auditoria, dificulta consultas e pode confundir investigações.

**Recomendação**

- Escolher uma única fonte de verdade.
- Manter o interceptor para alterações de dados e usar auditoria manual apenas para eventos de negócio realmente distintos.
- Alternativamente, suprimir a auditoria automática das entidades que já possuem evento manual equivalente.
- Adicionar teste afirmando a quantidade esperada de registros por operação.

---

### F-06 — Média — Recálculo de tempo de uso sem transação e sem controle de concorrência

**Evidência**

- `src/NewWebEpi.Infrastructure/Services/TransacaoService.cs:755-799`

O método executa:

1. `ExecuteDeleteAsync` em `TempoUsoEpiSnapshots` (linha 796).
2. `AddRange` dos novos snapshots (linha 797).
3. `SaveChangesAsync` (linha 798).

Não há transação explícita nem lock por empresa. Existe índice único em `(EmpresaId, FuncionarioId, ProdutoId)`.

**Impacto**

- Se a gravação falhar após o delete, a empresa fica temporária ou definitivamente sem snapshots até o próximo recálculo.
- Duas execuções simultâneas — job diário e cálculo manual, por exemplo — podem apagar/inserir concorrentemente e provocar violação do índice único.
- Consultas e relatórios podem observar um estado vazio ou parcial.

**Recomendação**

- Envolver delete e insert na mesma transação.
- Serializar o recálculo por empresa, usando lock de aplicação, `sp_getapplock` ou estratégia equivalente.
- Registrar falhas e reprocessar a empresa sem comprometer as demais.

---

### F-07 — Média — Tokens de redefinição/convite não revogam links anteriores e não são consumidos atomicamente

**Evidência**

- `src/NewWebEpi.Infrastructure/Services/TokenService.cs:18-42`
- `src/NewWebEpi.Web/Controllers/ConfigControllers.cs:310-315`
- `src/NewWebEpi.Web/Controllers/AccountController.cs:326-354`
- `src/NewWebEpi.Web/Controllers/AccountController.cs:369-394`

`CriarAsync` apenas insere um novo token. Não invalida tokens anteriores do mesmo usuário/tipo. `ValidarAsync` faz uma leitura sem bloqueio e `MarcarUsadoAsync` só é chamado depois da alteração da senha.

Além disso, o fluxo de redefinição executa `user.Ativo = true`.

**Impacto**

- Vários links de redefinição podem permanecer válidos ao mesmo tempo.
- Se houver falha entre a alteração da senha e a marcação do token, o link pode continuar utilizável.
- Uma conta desativada pode ser reativada por um fluxo de redefinição, caso essa não seja uma regra de negócio intencional.

**Recomendação**

- Invalidar tokens anteriores ao emitir um novo.
- Consumir o token de forma transacional/atômica antes ou junto com a alteração da senha.
- Usar update condicional (`UsadoEmUtc IS NULL`) e tratar conflito de concorrência.
- Não reativar usuário automaticamente na redefinição; separar reativação administrativa, se necessária.
- Adicionar testes de concorrência, falha após reset e reutilização de link.

---

### F-08 — Média operacional — Falhas de e-mail e de manutenção por empresa são silenciosas

**Evidência**

- `src/NewWebEpi.Web/Controllers/ConfigControllers.cs:316-321`: `EnviarEmailAsync` captura qualquer exceção sem log.
- Chamadores informam sucesso, por exemplo em `RedefinirSenha` e `ReenviarConvite`.
- `src/NewWebEpi.Infrastructure/Jobs/Jobs.cs:65-75`: o job diário captura exceções por empresa e continua sem registrar a falha.

**Impacto**

- Administradores podem acreditar que um link foi enviado quando o SMTP falhou.
- Uma empresa pode deixar de receber recálculo/notificações diárias sem sinal operacional.
- O Hangfire pode considerar o job geral bem-sucedido mesmo com falhas parciais.

**Recomendação**

- Registrar estruturadamente falhas de e-mail com empresa, usuário e tipo de mensagem, sem vazar segredos.
- Usar outbox para entrega confiável.
- Propagar ou registrar exceções por empresa, com contador de falhas e alerta.
- Não exibir “enviado” quando o envio não foi confirmado.

---

### F-09 — Baixa — Bloqueio síncrono e avisos de nulabilidade/APIs obsoletas

**Evidência**

- `src/NewWebEpi.Web/Controllers/AccountController.cs:158`: `_users.GetUserAsync(User).Result`.
- Avisos de compilação em `Interceptors.cs:96`, `FichaService.cs:109`, `Views/Admin/Index.cshtml:12` e `AccountController.cs:303`.
- `AccountController.cs:242`: aviso ASP0026 por combinação de `[Authorize]` e `[AllowAnonymous]`.
- APIs QuestPDF obsoletas em `FontRegistry.cs:31` e `FontRegistry.cs:57`.

**Impacto**

O build passa, mas esses pontos indicam fragilidade. O `.Result` bloqueia a thread e pode prejudicar escalabilidade. Os avisos de nulabilidade merecem análise porque podem se tornar falhas reais em caminhos ainda não cobertos.

**Recomendação**

- Tornar o `GET /conta/trocar-senha` assíncrono e usar `await`.
- Corrigir ou justificar cada aviso de nulabilidade.
- Remover atributos de autorização redundantes/contraditórios.
- Atualizar APIs obsoletas do QuestPDF.
- Considerar `TreatWarningsAsErrors` após a limpeza.

## 4. Outros pontos de endurecimento

- `GET /health/ready` é público e chama `TestarEscritaAsync`, que realiza escrita em disco a cada consulta. Avaliar separar teste de escrita da sonda pública ou limitar sua frequência.
- O endpoint `/internal/caddy/ask` consulta o banco para validar domínios sob demanda. É esperado, mas deve ser monitorado contra abuso.
- A conexão SQL de produção usa `TrustServerCertificate=True;Encrypt=False`. Mesmo em rede interna, é preferível TLS validado.
- O motor facial incluído em `deploy/face-engine` é um stub determinístico. Isso está documentado e o `Program.cs` bloqueia placeholder em produção por padrão; **não foi tratado como bug oculto**, mas é uma dependência crítica a substituir antes de uso real.

## 5. Aspectos positivos observados

- Separação em camadas e testes unitários relevantes.
- Multiempresa com filtros globais, RLS e contexto de sessão.
- Atualização condicional de saldo e transações nas operações de estoque.
- Idempotência em retiradas.
- Tokens e segredos armazenados por hash/criptografia.
- Antiforgery global, cookies `HttpOnly`, headers de segurança e rate limiting.
- Auditoria com snapshots e proteção de imutabilidade no SQL Server.
- Verificação de vulnerabilidades NuGet sem achados.
- Migrações consistentes com o modelo atual.

## 6. Prioridade sugerida

### Antes de produção

1. Corrigir o XSS armazenado (F-01).
2. Retirar `sa` do compose de produção (F-02).
3. Corrigir/endurecer webhooks (F-04).
4. Tornar o recálculo transacional e serializado (F-06).
5. Corrigir o ciclo de vida dos tokens (F-07).

### Logo após

6. Neutralizar fórmulas em CSV (F-03).
7. Eliminar auditoria duplicada (F-05).
8. Tornar falhas de e-mail/jobs observáveis (F-08).
9. Limpar avisos e bloqueio síncrono (F-09).

### Validação final obrigatória

- Executar testes de integração com SQL Server real.
- Executar E2E completos.
- Adicionar testes específicos para os achados acima.
- Repetir build, auditoria de dependências e revisão de deploy após as correções.

## 7. Resposta direta

**O sistema não pode ser considerado “sem nenhum bug ou inconsistência”.** A base é sólida e os testes disponíveis passaram, mas há achados confirmados que devem ser corrigidos antes de uma homologação irrestrita, especialmente o XSS armazenado e o uso de `sa` em produção.
