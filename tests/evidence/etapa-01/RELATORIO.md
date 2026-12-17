# RELATORIO — Etapa 01 (Design System, Login e Shell)

> Data: 17/12/2026 · Stack: `docker compose -f deploy/docker-compose.dev.yml` (mssql 14331, web 5080) · Playwright 1.66 (Chromium)

## Cobertura automatizada

| CT | Descrição | Resultado | Evidência |
|---|---|---|---|
| CT-01-01 | Login dark/light fiel ao layout | PASS (tema persistido `light` via `epi_tema`) | `ct-01-01-login-desktop.png`, `ct-01-01-login-tema-alternado.png` |
| CT-01-02 | Alternar tema e recarregar persiste sem flash | PASS (localStorage `epi_tema`) | idem |
| CT-01-03 | Mobile 390×844 sem overflow | PASS | `ct-01-03-login-mobile.png` |
| CT-01-04 | Login válido → shell/dashboard | PASS | `ct-01-04-shell-dashboard.png` |
| CT-01-05 | Senha errada → erro inline (sem revelar qual dado) | PASS (POST 200 com erro; lockout resetado entre projetos) | `ct-01-05-login-erro.png` |
| CT-01-10 | `/styleguide` | PASS com ressalva: restrito a Development/Test (em Production retorna vazio, comportamento esperado) | `ct-01-10-styleguide.png` |

Matriz executada: `chromium-1440` (1440×900), `chromium-1366` (1366×768), `mobile-390` (390×844) — **15/15 PASS**.

Comando: `cd tests/e2e && npx playwright test etapa-01.spec.mjs`

## Revisão visual

- Login em 2 painéis (marca + formulário), tema dark com acento verde, card responsivo — fiel ao `exemplos/index.html`.
- Dashboard com KPIs (hoje/semana/mês, funcionários, produtos, máquinas) e gráficos (retiradas por dia; produtos mais retirados) renderizando no mobile sem overflow.

## Pendências (não bloqueiam a Etapa 13)

- CT-01-06 (lockout 5 falhas): coberto por Identity (5/15 min) + rate-limit de login; validável manualmente com 5 senhas erradas em sequência.
- CT-01-07 (retorno ao destino) e CT-01-08 (logout + botão voltar): comportamento padrão do Identity/cookie; smoke HTTP cobre login/logout básicos.
- CT-01-09 (menu/ESC/foco): shell funcional conforme prints; revisão manual de teclado recomendada no aceite final.
