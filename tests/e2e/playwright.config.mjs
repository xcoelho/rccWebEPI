// Configuração Playwright mínima (Etapa 1 evidências + Etapa 13 gate).
// Variáveis: EPI_BASE_A (padrão http://empresa-a.localhost:5080), EPI_USUARIO, EPI_SENHA.
import { defineConfig, devices } from '@playwright/test';

const baseA = process.env.EPI_BASE_A || 'http://empresa-a.localhost:5080';

export default defineConfig({
  testDir: '.',
  timeout: 60_000,
  expect: { timeout: 10_000 },
  fullyParallel: false,
  workers: 1,
  reporter: [['list']],
  outputDir: 'test-results',
  use: {
    baseURL: baseA,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure'
  },
  projects: [
    {
      name: 'chromium-1440',
      use: { ...devices['Desktop Chrome'], viewport: { width: 1440, height: 900 } }
    },
    {
      name: 'chromium-1366',
      use: { ...devices['Desktop Chrome'], viewport: { width: 1366, height: 768 } }
    },
    {
      name: 'mobile-390',
      use: { ...devices['Pixel 5'], viewport: { width: 390, height: 844 } }
    }
  ]
});
