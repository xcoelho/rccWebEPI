// Proxy local p/ teste remoto: recebe do tunel (Host = *.trycloudflare.com)
// e reescreve o Host para empresa-a.localhost antes de entregar a stack.
// Uso: node proxy-tunel.mjs [porta]  (padrao 18099)
import http from 'node:http';

const PORT = Number(process.argv[2] || 18099);
const UPSTREAM = 'http://127.0.0.1:5080';
const TENANT_HOST = 'empresa-a.localhost';

const server = http.createServer((req, res) => {
  const headers = { ...req.headers, host: TENANT_HOST };
  const up = http.request(UPSTREAM + req.url, { method: req.method, headers }, (upRes) => {
    res.writeHead(upRes.statusCode || 502, upRes.headers);
    upRes.pipe(res);
  });
  up.on('error', (e) => { try { res.writeHead(502); res.end('upstream error'); } catch {} console.error('upstream:', e.message); });
  req.pipe(up);
});
server.listen(PORT, '127.0.0.1', () => console.log('proxy-tunel escutando em 127.0.0.1:' + PORT));
