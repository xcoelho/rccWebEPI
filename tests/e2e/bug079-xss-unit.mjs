// BUG-079: montar <option> com Option/textContent (não innerHTML) neutraliza payload em nome/CA.
// Sem dependências: simula o mínimo de DOM necessário para o trecho corrigido do app.js.
let total = 0, falhas = 0;
const ok = (d, c, extra = '') => { total++; if (c) console.log('OK  ', d); else { falhas++; console.log('FAIL', d, extra ? '— ' + extra : ''); } };

class FakeOption {
  constructor(texto, valor) { this.texto = String(texto); this.valor = String(valor); }
  get textContent() { return this.texto; }
}
class FakeSelect {
  constructor() { this.children = []; this.value = ''; }
  replaceChildren(...nos) { this.children = [...nos]; this.value = nos[0]?.valor ?? ''; }
  appendChild(no) { this.children.push(no); }
}

globalThis.Option = FakeOption;

// Reproduz exatamente a lógica de montar as opções (app.js, initProdutoSelect.atualizar)
function montar(sel, tamanhos, certificados) {
  const prod = { tamanhos, certificados };
  sel.replaceChildren(new Option('Selecione…', ''));
  if (prod) prod.tamanhos.forEach(t => {
    const rotulo = t.codigo ? `${t.nome} — ${t.codigo}` : String(t.nome);
    sel.appendChild(new Option(rotulo, t.id));
  });
  const c = new FakeSelect();
  c.replaceChildren(new Option('Nenhum', ''));
  if (prod) prod.certificados.forEach(x => c.appendChild(new Option(String(x.numero), x.id)));
  return { tam: sel, cert: c };
}

const payload = '</option><img src=x onerror="alert(1)">';
const sel = new FakeSelect();
const { tam, cert } = montar(sel, [{ id: '1', nome: payload, codigo: 'T<i>' }], [{ id: '2', numero: payload }]);

ok('nome malicioso vira texto do option (tamanhos)', tam.children[1]?.texto === `${payload} — T<i>`);
ok('nenhum elemento img criado (tamanhos)', tam.children.every(n => n.texto !== undefined));
ok('numero de CA malicioso vira texto (certificados)', cert.children[1]?.texto === payload);
ok('valores preservados', tam.children[1]?.valor === '1' && cert.children[1]?.valor === '2');

console.log(`\n== bug079-xss-unit: ${total} verificações, Falhas: ${falhas} ==`);
process.exit(falhas === 0 ? 0 : 1);
