// E2E Playwright com câmera falsa (--use-fake-device-for-media-stream): fluxo facial completo.
// Uso: cd tests/e2e && npx playwright test entrega-camera-falsa.spec.mjs --project=chromium-1440
// Requer stack dev no ar (empresa-a.localhost:5080), Development com FaceEngine stub.
import { test, expect } from '@playwright/test';
import http from 'node:http';

const USUARIO = process.env.EPI_USUARIO || 'admin';
const SENHA = process.env.EPI_SENHA || 'Admin@2026!';
const BASE_URL = process.env.EPI_BASE_A || 'http://empresa-a.localhost:5080';
const TOKEN_RE = /name="__RequestVerificationToken"[^>]*value="([^"]+)"/;
const GUID_RE = /[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}/;
const b64 = texto => Buffer.from(texto, 'utf8').toString('base64');

function httpReq(method, url, { body, headers = {} } = {}) {
  return new Promise((resolve, reject) => {
    const u = new URL(url);
    const req = http.request(
      { hostname: u.hostname, port: u.port, path: u.pathname + u.search, method, headers: { ...headers, Host: u.host } },
      res => {
        const chunks = [];
        res.on('data', c => chunks.push(c));
        res.on('end', () => resolve({
          status: res.statusCode,
          headers: res.headers,
          text: Buffer.concat(chunks).toString('utf8')
        }));
      }
    );
    req.on('error', reject);
    if (body) req.write(body);
    req.end();
  });
}

class Api {
  constructor(base) { this.base = base; this.cookies = new Map(); }
  headers(extra = {}) {
    const h = { ...extra };
    if (this.cookies.size) h.Cookie = [...this.cookies].map(([k, v]) => `${k}=${v}`).join('; ');
    return h;
  }
  absorver(res) {
    const setCookie = res.headers['set-cookie'] || [];
    for (const sc of setCookie) {
      const par = sc.split(';')[0];
      const i = par.indexOf('=');
      const k = par.slice(0, i).trim();
      const v = par.slice(i + 1);
      if (!v || /expires=Thu, 01 Jan 1970/i.test(sc)) this.cookies.delete(k);
      else this.cookies.set(k, v);
    }
  }
  async req(path, { method = 'GET', form, json, headers = {} } = {}) {
    const h = this.headers(headers);
    let body;
    if (form) {
      body = new URLSearchParams(form).toString();
      h['Content-Type'] = 'application/x-www-form-urlencoded';
      method = 'POST';
    } else if (json) {
      body = JSON.stringify(json);
      h['Content-Type'] = 'application/json';
      h.Accept = 'application/json';
      h['X-Requested-With'] = 'fetch';
      method = 'POST';
    }
    const res = await httpReq(method, this.base + path, { body, headers: h });
    this.absorver(res);
    let parsed = null;
    try { parsed = JSON.parse(res.text); } catch (_) { }
    return { ...res, json: parsed, location: res.headers.location || '' };
  }
  tokenDe(html) { return (html.match(TOKEN_RE) || [])[1] || ''; }
  async login() {
    const page = await this.req('/entrar');
    return this.req('/entrar', { form: [['__RequestVerificationToken', this.tokenDe(page.text)], ['Usuario', USUARIO], ['Senha', SENHA]] });
  }
  async postForm(path, html, extra = []) {
    return this.req(path, { form: [['__RequestVerificationToken', this.tokenDe(html)], ...extra] });
  }
  async postJson(path, obj, tokenValue) {
    return this.req(path, { json: obj, headers: { RequestVerificationToken: tokenValue } });
  }
}

function funcionarioIdPorMatricula(html, matricula) {
  for (const bloco of html.split('<tr>')) {
    if (bloco.includes(`>${matricula}<`)) {
      const m = bloco.match(new RegExp(`/funcionarios/editar/(${GUID_RE.source})`));
      if (m) return m[1];
    }
  }
  return null;
}

test.use({
  permissions: ['camera'],
  launchOptions: {
    args: [
      '--use-fake-device-for-media-stream',
      '--use-fake-ui-for-media-stream',
      '--deny-permission-prompts',
      '--disable-dev-shm-usage'
    ]
  }
});

test.describe('Ponto de Entrega — câmera falsa (Playwright)', () => {

  test('prepara, captura frames da câmera falsa, confirma e exibe comprovante', async ({ page }) => {
    test.setTimeout(120_000);
    const api = new Api(BASE_URL);

    // Admin: login, parâmetros e ponto de entrega.
    const loginAdmin = await api.login();
    expect(loginAdmin.status, 'login admin via API').toBe(302);
    const bioPage = await api.req('/biometria');
    expect(bioPage.status).toBe(200);
    const armazemId = (bioPage.text.match(/<option value="([^"]+)">Portaria Central/) || [])[1];
    expect(armazemId, 'armazém Portaria Central na tela de biometria').toBeTruthy();

    const cfg = await api.postForm('/biometria/config', bioPage.text, [
      ['exigirConfirmacao', 'true'], ['limiarSimilaridade', '85'], ['exigirVivacidade', 'true'],
      ['permitirFallbackSenha', 'true'], ['permitirFallbackSupervisor', 'true']
    ]);
    expect(cfg.status, 'salvar parâmetros biométricos').toBe(302);

    const nomePonto = 'Posto Camera Falsa ' + Date.now();
    const criarPonto = await api.postForm('/biometria/pontos/salvar', bioPage.text, [['nome', nomePonto], ['armazemId', armazemId]]);
    expect(criarPonto.status).toBe(302);
    const pontosPage = await api.req('/biometria');
    const blocoPonto = pontosPage.text.split('data-ponto-id=').find(b => b.includes(nomePonto));
    const pontoId = blocoPonto ? (blocoPonto.match(GUID_RE) || [])[0] : null;
    expect(pontoId, 'ponto de entrega criado e listado').toBeTruthy();

    const gerar = await api.postForm(`/biometria/pontos/${pontoId}/codigo`, pontosPage.text, []);
    expect(gerar.status).toBe(302);
    const codigoPage = await api.req('/biometria');
    const codigo = (codigoPage.text.match(/id="codigo-pareamento-valor"[^>]*>\s*([A-Z0-9-]{4,12})/) || [])[1] || '';
    expect(codigo, 'código de pareamento exibido').toMatch(/^[0-9A-F]{4}-[0-9A-F]{4}$/);

    // Funcionário João (1001) + biometria ativa.
    const funcsPage = await api.req('/funcionarios');
    const joaoId = funcionarioIdPorMatricula(funcsPage.text, '1001');
    expect(joaoId, 'João (1001) localizado').toBeTruthy();
    const bioJoao = await api.req(`/biometria?funcionarioId=${joaoId}`);
    const captura = await api.postJson(`/biometria/${joaoId}/capturar`,
      { consentimentoAceito: true, consentimentoVersao: '1.0', frames: [b64('frame-a'), b64('frame-b'), b64('frame-c')] },
      api.tokenDe(bioJoao.text));
    expect(captura.status).toBe(200);
    expect(captura.json?.ok).toBe(true);

    // Navegador: parear o tablet, logar como operador e preparar a entrega.
    await page.goto('/entrega/parear');
    await page.locator('#codigo-pareamento').fill(codigo);
    await page.getByRole('button', { name: /parear tablet/i }).click();
    await expect(page).toHaveURL(/\/entrar/);

    await page.getByLabel(/usuário|e-mail|email/i).first().fill(USUARIO);
    await page.getByLabel(/senha/i).first().fill(SENHA);
    await page.getByRole('button', { name: /entrar|acessar|login/i }).first().click();
    await page.waitForURL(/\/entrega(\?|$)/);
    await expect(page.getByText(/Entregas pendentes/i).first()).toBeVisible();

    await page.goto(`/entrega/preparar?funcionarioId=${joaoId}`);
    await expect(page.getByRole('button', { name: /Iniciar conferência/i }).first()).toBeVisible();
    const marcados = page.locator('input[name="item"]:checked:not([disabled])');
    if (await marcados.count() === 0) {
      await page.locator('input[name="item"]:not([disabled])').first().check();
    }
    await page.getByRole('button', { name: /Iniciar conferência/i }).first().click();
    await page.waitForURL(new RegExp(`/entrega/${GUID_RE.source}/confirmar`));

    // Câmera: iniciar a captura facial com o dispositivo falso.
    await expect(page.locator('#pe-btn-iniciar')).toBeVisible();
    const facialPromise = page.waitForResponse(res =>
      res.url().includes('/facial') && res.request().method() === 'POST');
    await page.locator('#pe-btn-iniciar').click();
    const facialResp = await facialPromise;
    expect(facialResp.status(), 'POST /facial com câmera falsa').toBe(200);
    const facialBody = await facialResp.json();
    expect(facialBody.aprovado, `facial aprovada (motivo=${facialBody.motivo})`).toBe(true);

    await expect(page.locator('#pe-success-state')).toBeVisible();
    await expect(page.locator('#pe-score')).toContainText('%');
    await page.screenshot({ path: 'test-results/entrega-camera-falsa-identidade.png', fullPage: true });

    // Confirmar: deve navegar para o comprovante com código EPI-XXXX-XXXX.
    await page.locator('#pe-btn-confirmar').click();
    await page.waitForURL(new RegExp(`/entrega/${GUID_RE.source}/comprovante`));
    await expect(page.locator('body')).toContainText(/EPI-[A-Z2-9]{4}-[A-Z2-9]{4}/);
    await expect(page.locator('body')).toContainText(/Biometria facial/);
    await page.screenshot({ path: 'test-results/entrega-camera-falsa-comprovante.png', fullPage: true });
  });
});
