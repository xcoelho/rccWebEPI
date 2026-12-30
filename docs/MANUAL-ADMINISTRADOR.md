# Manual do Administrador — NewWebEpi (Gestão de EPI)

> Sistema web multi-tenant de controle de EPIs: retiradas, devoluções, trocas, estoque, fichas em PDF, relatórios, notificações e API. Cada empresa acessa pelo seu subdomínio (`{slug}.dominio`).

## 1. Acesso e contas

| Quem | Onde entra | Credencial inicial (dev/seed; em produção o AdminRC é criado com `SEED_ADMINRC_PASSWORD`) |
|---|---|---|
| **AdminRC** (plataforma) | Host base (`sistema.seudominio.com.br/admin`) | dev: `admin@adminrc.local` / `AdminRC@2026!` |
| **AdminEmpresa** | `empresa-a.dominio` | dev: `admin` / `Admin@2026!` |
| Supervisor | `empresa-a.dominio` | dev: `supervisora` / `Super@2026!` |

- Senhas: mínimo 10 caracteres com maiúscula, minúscula, dígito e especial. Lockout após 5 falhas (15 min) + rate-limit de login.
- **2FA obrigatório** para AdminRC/AdminEmpresa (em dev, o seed usa `Requer2FA=false` para facilitar testes).
- Primeiro login com senha provisória obriga a troca (`DeveTrocarSenha`).
- Esqueci a senha: fluxo por e-mail (token de uso único); convites de novos usuários idem.

## 2. Onboarding (AdminRC)

1. Login no host base → **Nova empresa**: slug, CNPJ (validado), razão social, cidade/UF/CEP.
2. O sistema cria a empresa, as regras de negócio padrão e o primeiro **AdminEmpresa** com senha provisória.
3. Para ativar/desativar: lista de empresas → ativar/desativar (desativada bloqueia login e rotas do tenant).

## 3. Configurações da empresa

- **Config. da Empresa**: logo (preview/upload), nome fantasia*, CNPJ*, razão social, endereço completo. O logo/nome propagam para login e shell.
- **Regras de Negócio** (3 interruptores + parâmetros):
  - Retirada obrigatória (EPI vencido exige reposição na mesma retirada — R02);
  - Bloqueio de tamanho por funcionário (outro tamanho exige supervisor + motivo — R03);
  - Captura automática de tamanhos (primeira retirada grava o tamanho — R04).
  - Janela “A vencer” (padrão 30 dias) e estoque baixo padrão (10).
- **Níveis de Acesso Web**: matriz entidade × Visualizar/Editar + setores permitidos (ou “Todos os Setores”). Sem permissão: menu/botão ocultos, URL direta ou POST → 403. Exclusão com membros é bloqueada.
- **Usuários**: criar/editar (nome, login, e-mail, nível de acesso, ativo), convite por e-mail, redefinição de senha, vínculo opcional a funcionário.

## 4. Cadastros

- **Organização**: Setores, Funções, Centros de Custo (CRUD + importar/exportar; nome único por empresa).
- **Estoque**: Produtos (tempo máximo de uso, tamanhos, certificados/CA, imagem, permite devolução, estoque mínimo), Armazéns/Pontos de Entrega, Saldos e Movimentações (ledger imutável). Badges: Sem estoque / Estoque baixo.
- **Operação**: Grupos (regras de produtos com quantidade/período + treinamentos), Treinamentos (arquivos PDF e vídeos MP4/WebM com validação), Máquinas (canais, status, logs operacionais).
- **Funcionários**: marcar **Desligado** desativa o usuário web vinculado, revoga a biometria facial ativa e remove a senha do dispositivo. Na importação em modo **atualizar**, só as colunas presentes no arquivo são alteradas e situação vazia mantém a atual.

## 5. Operação diária

- **Registrar Retirada/Devolução/Troca**: funcionário ativo + grupo; validações R01–R07 (grupo, bloqueio de tamanho/itens, estoque, devolução ≤ retirada). Baixa/entrada atômica de estoque com movimentação auditável.
- **Fichas de EPI**: modelos com editor visual (seções reordenáveis, preview A4) → PDF QuestPDF com código de verificação + QR; emissão individual ou em lote (ZIP via job). Verificação pública em `/fichas/verificar/{codigo}`.
- **Relatórios**: Retiradas, Devoluções, Trocas, Registros de Treinamento e Tempo de Uso (job diário 03:00 + “Recalcular”). Exportações XLSX/CSV com filtros; arquivos grandes via job em background.
- **Dashboard**: KPIs (hoje/semana/mês) e gráficos; respeita a restrição de setor do nível de acesso.

## 6. Biometria facial e Ponto de Entrega

- **Configurações → Biometria facial** (`/biometria`): parâmetros por empresa (**Exigir confirmação no Ponto de Entrega**, limiar de similaridade 83–95, vivacidade e fallbacks por senha do dispositivo/supervisor), cadastro/revogação da biometria e pontos de entrega.
- **Cadastro da biometria**: selecione o funcionário, colha o aceite do termo de consentimento exibido e clique em **Capturar e cadastrar** (ou **Recadastrar biometria**). São capturadas 3 imagens da câmera frontal; o servidor gera e guarda apenas o **template cifrado** — nenhuma foto é armazenada. **Revogar biometria** apaga o template e registra auditoria.
- **Pontos de entrega e pareamento**: cadastre o ponto vinculado a um armazém tipo Ponto de Entrega, gere um **código de pareamento** (válido 15 minutos, uso único) e digite-o no tablet em `/entrega/parear` (pareamento válido por 180 dias); **Revogar ponto** desconecta o tablet.
- **Operação no posto**: com a confirmação facial ativa, a retirada tradicional é recusada e aponta para o Ponto de Entrega. O operador (permissão **Ponto de Entrega**, Editar) prepara a entrega no tablet; o funcionário confirma pela câmera (3 capturas, similaridade + vivacidade) ou por fallback autorizado. Indisponibilidade do motor facial **falha fechada** (sem bypass).
- A **senha do dispositivo** usada no fallback é definida em **Funcionários → Editar → Acesso**.
- As permissões **Biometria Facial** e **Ponto de Entrega** só funcionam com **Editar** ligado.

## 7. Notificações, logs e integração

- **Alertas**: estoque baixo, tempo máximo de uso, dispositivo offline, erro de retirada → e-mail aos destinatários (SMTP 587/465) com registro de envios e retentativa.
- **Logs de Auditoria / Operacionais**: filtros, drawer de detalhes (antes/depois em JSON) e exportação. Registros imutáveis no banco.
- **Integração de API**: chaves com expiração e IPs permitidos (CIDR); API `/api/v1` somente leitura com Bearer; webhooks com assinatura HMAC-SHA256 e retry. Documentação em `/api/docs`.

## 8. Segurança e privacidade

- Isolamento multi-tenant em 3 camadas: filtro global EF + RLS SQL Server (`SESSION_CONTEXT`) + testes automatizados cross-tenant.
- `AuditLogs` e `MovimentacoesEstoque` imutáveis (trigger nega UPDATE/DELETE).
- Arquivos fora do banco (storage local/S3), chaves sem PII (matrícula como identificador), logs sem dados sensíveis.

## 9. Suporte

Ver `docs/RUNBOOK-DEPLOY.md` (deploy, rollback, backup/restore, monitoramento) e `plano-execucao-newwebepi.md` (arquitetura, regras R01–R22, gates CT-XX).
