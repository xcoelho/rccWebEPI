# E2E — NewWebEpi

Dois níveis de teste ponta a ponta:

| Arquivo | O que faz | Dependências |
|---|---|---|
| `fluxos-http.mjs` | Fluxos principais via HTTP (Node puro): login, retirada, devolução, troca, movimentação, editor de ficha, PDF, exportação XLSX em background, chave de API | Nenhuma (Node 24) |
| `*.spec.mjs` (Playwright) | Navegador real (Chromium): login, shell, temas, mobile, styleguide; gera prints em `tests/evidence/etapa-XX/` | `npm install` + `npx playwright install chromium` |

## Playwright

```bash
# stack dev no ar em http://empresa-a.localhost:5080
cd tests/e2e
npm install
npx playwright install chromium
npm test
```

Variáveis: `EPI_BASE_A` (padrão `http://empresa-a.localhost:5080`), `EPI_USUARIO`, `EPI_SENHA`.

Matriz: projetos `chromium-1440` (1440×900), `chromium-1366` (1366×768) e `mobile-390` (390×844).
Evidências visuais: `tests/evidence/etapa-01/*.png`.

## HTTP puro (já validado na Etapa 0)

```bash
node tests/e2e/fluxos-http.mjs
```
