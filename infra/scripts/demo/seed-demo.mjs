#!/usr/bin/env node
/**
 * Empresas de demonstração para vídeos e apresentações (dados 100% fictícios).
 *
 * Cria, pela própria API (com todas as regras de negócio), duas empresas completas:
 *   1. Pizzaria Bella Napoli  (perfil Alimentação)
 *   2. Moda Urbana Store      (perfil Varejo)
 * com aparência, equipe, categorias, produtos com fotos, grade, complementos, combos,
 * estoque, fornecedores, clientes, tabelas de preço e promoções.
 *
 * Uso (API rodando em http://localhost:5080):
 *   node infra/scripts/demo/seed-demo.mjs
 *   ORBE_API=http://localhost:5090 node infra/scripts/demo/seed-demo.mjs
 *
 * Os acessos ficam em infra/scripts/demo/README.md. Rodar de novo não duplica: empresa que
 * já existe (mesmo e-mail) é pulada.
 */
import { randomUUID } from 'node:crypto';
import zlib from 'node:zlib';

const API = process.env.ORBE_API ?? 'http://localhost:5080';
const PASSWORD = 'Demo@2026';

// ---------------------------------------------------------------- HTTP

class Api {
  constructor(token) {
    this.token = token;
  }

  async call(method, path, body, { allow = [] } = {}) {
    const headers = { Accept: 'application/json' };
    if (this.token) headers.Authorization = `Bearer ${this.token}`;
    if (method === 'POST' || method === 'PATCH') headers['Idempotency-Key'] = randomUUID();
    let payload;
    if (body instanceof FormData) payload = body;
    else if (body !== undefined) {
      headers['Content-Type'] = 'application/json';
      payload = JSON.stringify(body);
    }
    const response = await fetch(`${API}/api/v1${path}`, { method, headers, body: payload });
    const text = await response.text();
    const data = text ? safeJson(text) : undefined;
    if (!response.ok && !allow.includes(response.status)) {
      throw new Error(`${method} ${path} → ${response.status}: ${typeof data === 'object' ? JSON.stringify(data) : text}`);
    }
    return { status: response.status, data };
  }

  get = (p) => this.call('GET', p).then((r) => r.data);
  post = (p, b, o) => this.call('POST', p, b, o).then((r) => r.data);
  put = (p, b) => this.call('PUT', p, b).then((r) => r.data);
}

const safeJson = (t) => {
  try {
    return JSON.parse(t);
  } catch {
    return t;
  }
};

// ---------------------------------------------------------------- Fotos (PNG gerado, sem dependências)

const CRC_TABLE = Array.from({ length: 256 }, (_, n) => {
  let c = n;
  for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
  return c >>> 0;
});
const crc32 = (buf) => {
  let c = 0xffffffff;
  for (const b of buf) c = CRC_TABLE[(c ^ b) & 0xff] ^ (c >>> 8);
  return (c ^ 0xffffffff) >>> 0;
};
const chunk = (type, data) => {
  const len = Buffer.alloc(4);
  len.writeUInt32BE(data.length);
  const td = Buffer.concat([Buffer.from(type), data]);
  const crc = Buffer.alloc(4);
  crc.writeUInt32BE(crc32(td));
  return Buffer.concat([len, td, crc]);
};
const hsl = (h, s, l) => {
  const a = s * Math.min(l, 1 - l);
  const f = (n) => {
    const k = (n + h / 30) % 12;
    return Math.round(255 * (l - a * Math.max(-1, Math.min(k - 3, 9 - k, 1))));
  };
  return [f(0), f(8), f(4)];
};

/** Foto "de estúdio": fundo em degradê e um objeto redondo com sombra, na cor do produto. */
function productPhoto(hue, shape = 'circle', size = 600) {
  const raw = Buffer.alloc((size * 3 + 1) * size);
  const bgTop = hsl(hue, 0.25, 0.94);
  const bgBottom = hsl(hue, 0.3, 0.82);
  const main = hsl(hue, 0.65, 0.5);
  const light = hsl(hue, 0.7, 0.68);
  const c = size / 2;
  const r = size * 0.32;
  for (let y = 0; y < size; y++) {
    raw[y * (size * 3 + 1)] = 0;
    for (let x = 0; x < size; x++) {
      const t = y / size;
      let px = bgTop.map((v, i) => Math.round(v + (bgBottom[i] - v) * t));
      // sombra
      const sx = (x - c) / (r * 1.05);
      const sy = (y - (c + r * 0.9)) / (r * 0.22);
      if (sx * sx + sy * sy < 1) px = px.map((v) => Math.round(v * 0.82));
      // objeto
      let inside;
      if (shape === 'bottle') inside = Math.abs(x - c) < r * 0.42 && y > c - r * 1.1 && y < c + r * 0.85 || (Math.abs(x - c) < r * 0.16 && y > c - r * 1.45 && y <= c - r * 1.1);
      else if (shape === 'shirt') inside = (Math.abs(x - c) < r * 0.7 && y > c - r * 0.75 && y < c + r * 0.9) || (Math.abs(x - c) < r * 1.15 && y > c - r * 0.75 && y < c - r * 0.25);
      else if (shape === 'box') inside = Math.abs(x - c) < r * 0.85 && Math.abs(y - c) < r * 0.7;
      else inside = (x - c) ** 2 + (y - c) ** 2 < r * r;
      if (inside) {
        const lx = (x - (c - r * 0.35)) / r;
        const ly = (y - (c - r * 0.35)) / r;
        const glow = Math.max(0, 1 - Math.sqrt(lx * lx + ly * ly) * 1.6);
        px = main.map((v, i) => Math.round(v + (light[i] - v) * glow));
        if (shape === 'circle' && (x - c) ** 2 + (y - c) ** 2 > (r * 0.86) ** 2) px = hsl(hue + 25, 0.55, 0.42); // borda (pizza, prato)
      }
      raw.set(px, y * (size * 3 + 1) + 1 + x * 3);
    }
  }
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(size, 0);
  ihdr.writeUInt32BE(size, 4);
  ihdr[8] = 8; // bits
  ihdr[9] = 2; // RGB
  return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', ihdr), chunk('IDAT', zlib.deflateSync(raw)), chunk('IEND', Buffer.alloc(0))]);
}

async function uploadPhoto(api, name, hue, shape) {
  const form = new FormData();
  form.append('file', new Blob([productPhoto(hue, shape)], { type: 'image/png' }), `${name}.png`);
  const file = await api.post('/files?purpose=catalog_image', form);
  return file.id;
}

// ---------------------------------------------------------------- Empresa

async function createCompany({ businessName, profileCode, ownerName, email, phone, document, slug }) {
  const pub = new Api();
  const signup = await pub.call('POST', '/public/platform/signup', { businessName, profileCode, ownerName, email, phone, password: PASSWORD, document, slug }, { allow: [409, 400] });
  if (signup.status === 201 || signup.status === 200) {
    const session = await pub.post('/auth/login', { login: email, password: PASSWORD, tenantId: signup.data.tenantId });
    console.log(`  • ${businessName} criada (tenant ${signup.data.tenantId}).`);
    return new Api(session.accessToken);
  }

  // Já existe: entra e só continua se o catálogo ainda estiver vazio (execução anterior interrompida).
  const login = await pub.call('POST', '/auth/login', { login: email, password: PASSWORD }, { allow: [400, 401] });
  if (login.status !== 200) {
    console.log(`  • ${businessName}: já existe e não foi possível entrar — pulando.`);
    return null;
  }
  const api = new Api(login.data.accessToken);
  const items = await api.get('/catalog/items?pageSize=1');
  if (items.totalCount > 0) {
    console.log(`  • ${businessName}: já existe com dados — pulando.`);
    return null;
  }
  console.log(`  • ${businessName}: já existia vazia — completando.`);
  return api;
}

const money = (v) => Math.round(v * 100) / 100;

async function addTeam(api, people) {
  const roles = await api.get('/identity/roles');
  for (const p of people) {
    const role = roles.find((r) => r.systemCode === p.role) ?? roles.find((r) => r.name.toLowerCase().includes(p.role));
    await api.post('/identity/members', { name: p.name, email: p.email, phone: p.phone ?? null, password: PASSWORD, roleIds: role ? [role.id] : [] }, { allow: [409] });
  }
}

async function addCustomers(api, list) {
  const ids = [];
  for (const c of list) {
    const res = await api.call('POST', '/customers', { type: c.type ?? 'Individual', allowDuplicate: true, ...c, address: undefined, asset: undefined }, { allow: [409] });
    if (res.status !== 201) continue;
    const id = res.data;
    ids.push(id);
    if (c.address) await api.post(`/customers/${id}/addresses`, { label: 'Casa', address: c.address, isDefault: true });
    if (c.asset) await api.post(`/customers/${id}/assets`, c.asset, { allow: [400] });
    if (c.marketing) await api.post(`/customers/${id}/consents`, { purpose: 'marketing_whatsapp', granted: true, channel: 'balcao', text: 'Aceitou receber promoções no WhatsApp.' }, { allow: [400] });
  }
  return ids;
}

async function stockIn(api, locationId, itemId, quantity, unitCost, variantId = null, extra = {}) {
  await api.post('/inventory/movements', { itemId, variantId, locationId, kind: 'InitialBalance', quantity, unitCost, reason: 'Saldo inicial (demonstração)', ...extra });
}

const addr = (street, number, district, zipCode, city = 'São Paulo', state = 'SP') => ({ zipCode, street, number, complement: null, district, city, state, reference: null });

// ---------------------------------------------------------------- 1. Pizzaria

async function pizzaria() {
  console.log('\n🍕 Pizzaria Bella Napoli');
  const api = await createCompany({ businessName: 'Pizzaria Bella Napoli', profileCode: 'food_service', ownerName: 'Giovanni Rossi', email: 'demo.pizzaria@orbe.test', phone: '11987650001', slug: 'bella-napoli' });
  if (!api) return;

  await api.put('/org/settings', { logoUrl: null, primaryColor: '#B3261E', secondaryColor: '#2E7D32', fontFamily: 'Poppins', radius: 16, terminology: null });
  await addTeam(api, [
    { name: 'Carla Mendes', email: 'carla.caixa@orbe.test', role: 'cashier' },
    { name: 'Rafael Souza', email: 'rafael.garcom@orbe.test', role: 'waiter' },
    { name: 'Dona Lúcia', email: 'lucia.cozinha@orbe.test', role: 'kitchen' },
  ]);

  const cat = {};
  for (const [i, name] of ['Pizzas Salgadas', 'Pizzas Doces', 'Bebidas', 'Porções', 'Sobremesas', 'Insumos'].entries()) {
    cat[name] = await api.post('/catalog/categories', { name, order: i, isActive: true });
  }

  const borda = await api.post('/catalog/modifier-groups', {
    name: 'Borda recheada', min: 0, max: 1, allowRepeat: false, pricing: 'Sum',
    options: [['Catupiry', 9], ['Cheddar', 9], ['Chocolate', 11], ['Cream cheese', 10]].map(([name, price]) => ({ id: randomUUID(), name, price, linkedItemId: null, available: true })),
  });
  const adicionais = await api.post('/catalog/modifier-groups', {
    name: 'Adicionais', min: 0, max: 5, allowRepeat: true, pricing: 'Sum',
    options: [['Bacon', 6], ['Azeitona', 3], ['Ovo', 3], ['Cebola caramelizada', 5], ['Rúcula', 4]].map(([name, price]) => ({ id: randomUUID(), name, price, linkedItemId: null, available: true })),
  });
  const massa = await api.post('/catalog/modifier-groups', {
    name: 'Tipo de massa', min: 1, max: 1, allowRepeat: false, pricing: 'Sum',
    options: [['Tradicional', 0], ['Fina e crocante', 0], ['Integral', 4]].map(([name, price]) => ({ id: randomUUID(), name, price, linkedItemId: null, available: true })),
  });

  const pizzas = [
    ['Margherita', 'Molho de tomate, muçarela, tomate e manjericão fresco.', 54.9, 0],
    ['Calabresa', 'Calabresa fatiada, cebola roxa e azeitonas pretas.', 56.9, 15],
    ['Portuguesa', 'Presunto, ovos, cebola, ervilha, muçarela e azeitona.', 62.9, 35],
    ['Quatro Queijos', 'Muçarela, provolone, parmesão e gorgonzola.', 66.9, 48],
    ['Frango com Catupiry', 'Frango desfiado temperado e o legítimo Catupiry.', 62.9, 40],
    ['Pepperoni', 'Pepperoni importado e muçarela.', 69.9, 5],
    ['Napolitana', 'Muçarela, tomate, parmesão e alho frito.', 58.9, 10],
    ['Vegetariana', 'Abobrinha, berinjela, pimentão, champignon e cebola.', 59.9, 110],
  ];
  const pizzaIds = [];
  for (const [i, [name, desc, price, hue]] of pizzas.entries()) {
    const img = await uploadPhoto(api, name, hue, 'circle');
    pizzaIds.push(await api.post('/catalog/items', {
      type: 'Product', name: `Pizza ${name}`, sku: `PZ-${String(i + 1).padStart(2, '0')}`, price, costPrice: money(price * 0.32), unit: 'UN',
      categoryId: cat['Pizzas Salgadas'], shortDescription: desc, description: `${desc} Pizza grande com 8 fatias, assada em forno a lenha.`,
      trackStock: false, channels: ['pos', 'menu', 'ecommerce'], images: [img], modifierGroupIds: [massa, borda, adicionais], tags: i < 3 ? ['mais vendida'] : [],
      fiscal: { ncm: '19059090', cest: null, cfop: '5102', origin: 0, taxCode: '102', serviceCode: null, cbsIbsClass: null },
    }));
  }
  for (const [name, price, hue] of [['Chocolate com Morango', 59.9, 340], ['Romeu e Julieta', 54.9, 330], ['Banana com Canela', 52.9, 45]]) {
    const img = await uploadPhoto(api, name, hue, 'circle');
    await api.post('/catalog/items', {
      type: 'Product', name: `Pizza ${name}`, sku: `PZD-${name.slice(0, 3).toUpperCase()}`, price, costPrice: money(price * 0.3), unit: 'UN',
      categoryId: cat['Pizzas Doces'], shortDescription: 'Pizza doce broto (4 fatias).', trackStock: false, channels: ['pos', 'menu', 'ecommerce'], images: [img],
      modifierGroupIds: [borda], fiscal: { ncm: '19059090', cest: null, cfop: '5102', origin: 0, taxCode: '102', serviceCode: null, cbsIbsClass: null },
    });
  }

  const bebidas = [
    ['Coca-Cola 2L', 14.9, 7.2, '7894900011517', 0, 'bottle'],
    ['Guaraná Antarctica 2L', 12.9, 6.1, '7891991000826', 120, 'bottle'],
    ['Coca-Cola lata 350ml', 6.5, 2.9, '7894900010015', 0, 'bottle'],
    ['Suco natural de laranja 500ml', 9.9, 3.5, null, 30, 'bottle'],
    ['Água mineral 500ml', 4.0, 1.2, '7896045504831', 200, 'bottle'],
    ['Cerveja Heineken long neck', 9.9, 5.4, '7896045506873', 100, 'bottle'],
  ];
  const bebidaIds = [];
  for (const [i, [name, price, cost, ean, hue, shape]] of bebidas.entries()) {
    const img = await uploadPhoto(api, name, hue, shape);
    bebidaIds.push(await api.post('/catalog/items', {
      type: 'Product', name, sku: `BEB-${String(i + 1).padStart(2, '0')}`, price, costPrice: cost, unit: 'UN', categoryId: cat['Bebidas'],
      barcodes: ean ? [ean] : [], trackStock: true, channels: ['pos', 'menu', 'ecommerce'], images: [img],
      fiscal: { ncm: '22021000', cest: '0300700', cfop: '5405', origin: 0, taxCode: '500', serviceCode: null, cbsIbsClass: null },
    }));
  }

  const porcoes = [['Batata frita com cheddar e bacon', 34.9, 40], ['Calabresa acebolada', 32.9, 15], ['Frango a passarinho', 36.9, 35]];
  for (const [name, price, hue] of porcoes) {
    const img = await uploadPhoto(api, name, hue, 'box');
    await api.post('/catalog/items', { type: 'Product', name, sku: `POR-${name.slice(0, 3).toUpperCase()}`, price, costPrice: money(price * 0.35), unit: 'UN', categoryId: cat['Porções'], trackStock: false, channels: ['pos', 'menu'], images: [img] });
  }
  for (const [name, price, hue] of [['Petit gâteau com sorvete', 22.9, 20], ['Pudim de leite', 12.9, 38], ['Mousse de maracujá', 11.9, 52]]) {
    const img = await uploadPhoto(api, name, hue, 'circle');
    await api.post('/catalog/items', { type: 'Product', name, sku: `SOB-${name.slice(0, 3).toUpperCase()}`, price, costPrice: money(price * 0.3), unit: 'UN', categoryId: cat['Sobremesas'], trackStock: false, channels: ['pos', 'menu', 'ecommerce'], images: [img] });
  }

  // Combo (kit) e insumos com estoque e validade.
  const combo = await uploadPhoto(api, 'Combo família', 10, 'box');
  await api.post('/catalog/items', {
    type: 'Kit', name: 'Combo Família (2 pizzas + Coca 2L)', sku: 'COMBO-FAM', price: 119.9, unit: 'UN', categoryId: cat['Pizzas Salgadas'],
    shortDescription: 'Duas pizzas grandes salgadas à sua escolha + Coca-Cola 2L.', channels: ['pos', 'menu', 'ecommerce'], images: [combo], trackStock: false,
    kitComponents: [{ itemId: pizzaIds[1], quantity: 1, selectable: true }, { itemId: pizzaIds[0], quantity: 1, selectable: true }, { itemId: bebidaIds[0], quantity: 1, selectable: false }],
  });
  const insumos = [['Muçarela', 'KG', 38.9, 25], ['Calabresa', 'KG', 29.9, 12], ['Farinha de trigo 00', 'KG', 6.5, 80], ['Molho de tomate artesanal', 'KG', 14.0, 15], ['Caixa de pizza 35cm', 'UN', 1.8, 500]];
  const insumoIds = [];
  for (const [name, unit, cost] of insumos) {
    insumoIds.push(await api.post('/catalog/items', { type: 'Ingredient', name, sku: `INS-${name.slice(0, 4).toUpperCase()}`, price: cost, costPrice: cost, unit, fractional: unit === 'KG', categoryId: cat['Insumos'], trackStock: true, channels: [] }));
  }

  const locations = await api.get('/inventory/locations');
  const loja = locations.find((l) => l.isDefault)?.id ?? locations[0]?.id ?? (await api.post('/inventory/locations', { name: 'Loja', kind: 'Store', allowNegative: false, isActive: true, isDefault: true }));
  const stockQty = [48, 36, 96, 20, 120, 60];
  for (const [i, id] of bebidaIds.entries()) await stockIn(api, loja, id, stockQty[i], bebidas[i][2]);
  const soon = (days) => new Date(Date.now() + days * 86400000).toISOString().slice(0, 10);
  await stockIn(api, loja, insumoIds[0], 18.5, 38.9, null, { lotNumber: 'MUC-2611', lotExpiresOn: soon(12) });
  await stockIn(api, loja, insumoIds[1], 9.2, 29.9, null, { lotNumber: 'CAL-2611', lotExpiresOn: soon(20) });
  await stockIn(api, loja, insumoIds[2], 75, 6.5);
  await stockIn(api, loja, insumoIds[3], 4, 14.0, null, { lotNumber: 'MOL-2511', lotExpiresOn: soon(4) }); // vence logo: aparece nos alertas
  await stockIn(api, loja, insumoIds[4], 320, 1.8);

  await api.post('/inventory/suppliers', { name: 'Laticínios Serra Azul Ltda', tradeName: 'Serra Azul', document: '11222333000181', phone: '1133334444', email: 'vendas@serraazul.test', contactName: 'Marcos', paymentTermDays: 28, isActive: true });
  await api.post('/inventory/suppliers', { name: 'Distribuidora de Bebidas Paulista', tradeName: 'DBP', document: '45997418000153', phone: '1144445555', email: 'pedidos@dbp.test', contactName: 'Fernanda', paymentTermDays: 21, isActive: true });

  // Promoções: terça da pizza e happy hour de cerveja.
  await api.post('/catalog/promotions', { name: 'Terça da Pizza — 20% off', kind: 'Percent', value: 20, categoryIds: [cat['Pizzas Salgadas']], itemIds: [], channels: [], daysOfWeek: [2], isActive: true });
  await api.post('/catalog/promotions', { name: 'Happy hour: leve 3 cervejas, pague 2', kind: 'BuyXPayY', buyQuantity: 3, payQuantity: 2, itemIds: [bebidaIds[5]], categoryIds: [], channels: [], daysOfWeek: [4, 5], startTime: '18:00', endTime: '21:00', isActive: true });

  await addCustomers(api, [
    { name: 'Ana Paula Ferreira', phone: '11991234501', email: 'ana.ferreira@exemplo.test', tags: ['vip'], marketing: true, birthDate: '1988-04-12', address: addr('Rua Augusta', '1500', 'Consolação', '01304-001') },
    { name: 'Bruno Carvalho', phone: '11991234502', address: addr('Avenida Paulista', '900', 'Bela Vista', '01310-100'), marketing: true },
    { name: 'Camila Rocha', phone: '11991234503', email: 'camila.rocha@exemplo.test', tags: ['delivery'], address: addr('Rua Oscar Freire', '320', 'Jardim Paulista', '01426-000') },
    { name: 'Diego Martins', phone: '11991234504', address: addr('Rua Haddock Lobo', '595', 'Cerqueira César', '01414-001') },
    { name: 'Eduarda Lima', phone: '11991234505', email: 'duda.lima@exemplo.test', tags: ['vip', 'aniversariante'], marketing: true, address: addr('Rua Bela Cintra', '1200', 'Consolação', '01415-000') },
    { name: 'Felipe Andrade', phone: '11991234506', address: addr('Alameda Santos', '2100', 'Jardim Paulista', '01419-002') },
    { name: 'Gabriela Nunes', phone: '11991234507', email: 'gabi.nunes@exemplo.test', address: addr('Rua da Consolação', '2800', 'Cerqueira César', '01416-000') },
    { name: 'Henrique Barros', phone: '11991234508', tags: ['delivery'] },
    { name: 'Escritório Contábil Exata Ltda', type: 'Company', document: '19131243000197', phone: '1132223344', email: 'financeiro@exata.test', tags: ['empresa', 'pedido semanal'], address: addr('Rua Frei Caneca', '1000', 'Consolação', '01307-002') },
    { name: 'Isabela Teixeira', phone: '11991234509', birthDate: '1995-11-30', marketing: true },
  ]);
}

// ---------------------------------------------------------------- 2. Loja de roupas

async function loja() {
  console.log('\n👕 Moda Urbana Store');
  const api = await createCompany({ businessName: 'Moda Urbana Store', profileCode: 'retail', ownerName: 'Juliana Prado', email: 'demo.modaurbana@orbe.test', phone: '11987650003', slug: 'moda-urbana-store' });
  if (!api) return;

  await api.put('/org/settings', { logoUrl: null, primaryColor: '#1F2937', secondaryColor: '#F59E0B', fontFamily: 'Inter', radius: 8, terminology: null });
  await addTeam(api, [
    { name: 'Thiago Alves', email: 'thiago.vendas@orbe.test', role: 'attendant' },
    { name: 'Patrícia Gomes', email: 'patricia.caixa@orbe.test', role: 'cashier' },
    { name: 'Lucas Ribeiro', email: 'lucas.estoque@orbe.test', role: 'manager' },
  ]);

  const cat = {};
  for (const [i, name] of ['Camisetas', 'Calças', 'Bermudas', 'Tênis', 'Moletons', 'Acessórios'].entries()) {
    cat[name] = await api.post('/catalog/categories', { name, order: i, isActive: true });
  }

  const brand = await api.post('/catalog/brands', { name: 'Urbana Basics' });
  const locations = await api.get('/inventory/locations');
  const loja = locations.find((l) => l.isDefault)?.id ?? locations[0]?.id ?? (await api.post('/inventory/locations', { name: 'Loja', kind: 'Store', allowNegative: false, isActive: true, isDefault: true }));
  const deposito = await api.post('/inventory/locations', { name: 'Depósito', kind: 'Warehouse', allowNegative: false, isActive: true, isDefault: false });

  const fiscal = (ncm) => ({ ncm, cest: null, cfop: '5102', origin: 0, taxCode: '102', serviceCode: null, cbsIbsClass: null });
  const products = [
    { name: 'Camiseta Básica Algodão', sku: 'CAM-BAS', price: 59.9, compare: 79.9, cost: 18, cat: 'Camisetas', hue: 215, shape: 'shirt', grid: [['Tamanho', ['P', 'M', 'G', 'GG']], ['Cor', ['Preto', 'Branco', 'Azul']]], ncm: '61091000' },
    { name: 'Camiseta Oversized Estampada', sku: 'CAM-OVS', price: 89.9, cost: 27, cat: 'Camisetas', hue: 15, shape: 'shirt', grid: [['Tamanho', ['P', 'M', 'G', 'GG']], ['Cor', ['Off-white', 'Preto']]], ncm: '61091000' },
    { name: 'Calça Jeans Slim', sku: 'CAL-JSL', price: 179.9, compare: 219.9, cost: 62, cat: 'Calças', hue: 220, shape: 'box', grid: [['Tamanho', ['38', '40', '42', '44', '46']]], ncm: '62034200' },
    { name: 'Calça Jogger Moletom', sku: 'CAL-JOG', price: 139.9, cost: 45, cat: 'Calças', hue: 0, shape: 'box', grid: [['Tamanho', ['P', 'M', 'G']], ['Cor', ['Cinza mescla', 'Preto']]], ncm: '61034200' },
    { name: 'Bermuda Sarja', sku: 'BER-SAR', price: 99.9, cost: 32, cat: 'Bermudas', hue: 35, shape: 'box', grid: [['Tamanho', ['38', '40', '42', '44']], ['Cor', ['Bege', 'Verde militar']]], ncm: '62034300' },
    { name: 'Tênis Casual Urbano', sku: 'TEN-CAS', price: 249.9, compare: 299.9, cost: 98, cat: 'Tênis', hue: 0, shape: 'box', grid: [['Número', ['37', '38', '39', '40', '41', '42', '43']]], ncm: '64041900' },
    { name: 'Moletom Canguru com Capuz', sku: 'MOL-CAN', price: 199.9, cost: 66, cat: 'Moletons', hue: 260, shape: 'shirt', grid: [['Tamanho', ['P', 'M', 'G', 'GG']], ['Cor', ['Preto', 'Vinho', 'Cinza']]], ncm: '61102000' },
  ];
  const itemIds = [];
  for (const p of products) {
    const images = [await uploadPhoto(api, p.name, p.hue, p.shape), await uploadPhoto(api, `${p.name} 2`, p.hue + 30, p.shape)];
    const id = await api.post('/catalog/items', {
      type: 'Product', name: p.name, sku: p.sku, price: p.price, compareAtPrice: p.compare ?? null, costPrice: p.cost, unit: 'UN', categoryId: cat[p.cat], brandId: brand,
      shortDescription: `${p.name} da coleção Verão 2027.`, description: 'Tecido de alta qualidade, modelagem confortável e acabamento reforçado. Lavar à mão ou em máquina, no avesso.',
      trackStock: true, channels: ['pos', 'ecommerce'], images, tags: p.compare ? ['promoção'] : ['novidade'], fiscal: fiscal(p.ncm),
    });
    itemIds.push(id);
    const variants = await api.post(`/catalog/items/${id}/grid`, { attributes: p.grid.map(([attribute, values]) => ({ attribute, values })) });
    for (const [i, v] of variants.entries()) {
      await stockIn(api, loja, id, 2 + ((i * 7) % 9), p.cost, v.id);
      if (i % 3 === 0) await stockIn(api, deposito, id, 6 + (i % 5), p.cost, v.id);
    }
  }

  const acessorios = [
    ['Boné Aba Curva', 'ACE-BON', 69.9, 21, 200, '7898357410015'],
    ['Meia Cano Médio (kit 3 pares)', 'ACE-MEI', 39.9, 11, 330, '7898357410022'],
    ['Cinto de Couro Legítimo', 'ACE-CIN', 89.9, 28, 25, '7898357410039'],
    ['Mochila Urbana 20L', 'ACE-MOC', 159.9, 55, 190, '7898357410046'],
    ['Óculos de Sol Retrô', 'ACE-OCU', 119.9, 30, 45, '7898357410053'],
  ];
  for (const [name, sku, price, cost, hue, ean] of acessorios) {
    const img = await uploadPhoto(api, name, hue, 'box');
    const id = await api.post('/catalog/items', { type: 'Product', name, sku, price, costPrice: cost, unit: 'UN', categoryId: cat['Acessórios'], brandId: brand, barcodes: [ean], trackStock: true, channels: ['pos', 'ecommerce'], images: [img], fiscal: fiscal('42022220') });
    itemIds.push(id);
    await stockIn(api, loja, id, 8 + (Math.round(price) % 7), cost);
  }

  await api.post('/inventory/suppliers', { name: 'Confecções Horizonte Ltda', tradeName: 'Horizonte Têxtil', document: '04252011000110', phone: '4733221100', email: 'comercial@horizonte.test', contactName: 'Paulo', paymentTermDays: 30, isActive: true });
  await api.post('/inventory/suppliers', { name: 'Calçados Passo Firme S.A.', tradeName: 'Passo Firme', document: '60746948000112', phone: '5136547788', email: 'vendas@passofirme.test', contactName: 'Renata', paymentTermDays: 45, isActive: true });

  // Promoções e tabela de revenda.
  await api.post('/catalog/promotions', { name: 'Leve 3 camisetas, pague 2', kind: 'BuyXPayY', buyQuantity: 3, payQuantity: 2, categoryIds: [cat['Camisetas']], itemIds: [], channels: [], daysOfWeek: [], isActive: true });
  await api.post('/catalog/promotions', { name: 'Black Friday — 30% em tênis', kind: 'Percent', value: 30, categoryIds: [cat['Tênis']], itemIds: [], channels: ['ecommerce'], daysOfWeek: [], validFrom: '2026-11-20', validUntil: '2026-11-30', isActive: true });
  await api.post('/catalog/price-lists', {
    name: 'Revenda (atacado)', customerTag: 'revenda', isActive: true,
    entries: [
      { itemId: itemIds[0], variantId: null, minQuantity: 1, price: 44.9 }, { itemId: itemIds[0], variantId: null, minQuantity: 12, price: 39.9 },
      { itemId: itemIds[2], variantId: null, minQuantity: 1, price: 139.9 }, { itemId: itemIds[2], variantId: null, minQuantity: 6, price: 129.9 },
    ],
  });

  await addCustomers(api, [
    { name: 'Mariana Costa', phone: '11992345601', email: 'mari.costa@exemplo.test', tags: ['vip'], marketing: true, birthDate: '1992-07-08', address: addr('Rua Teodoro Sampaio', '1020', 'Pinheiros', '05406-050') },
    { name: 'Rodrigo Pereira', phone: '11992345602', email: 'rodrigo.p@exemplo.test', address: addr('Rua dos Pinheiros', '870', 'Pinheiros', '05422-001') },
    { name: 'Fernanda Oliveira', phone: '11992345603', tags: ['instagram'], marketing: true },
    { name: 'Gustavo Henrique', phone: '11992345604', document: '52998224725', address: addr('Rua Cardeal Arcoverde', '1500', 'Pinheiros', '05407-002') },
    { name: 'Larissa Moura', phone: '11992345605', email: 'lari.moura@exemplo.test', tags: ['vip'], marketing: true },
    { name: 'Boutique Estilo Fino ME', type: 'Company', document: '11444777000161', phone: '1934561234', email: 'compras@estilofino.test', tags: ['revenda'], address: addr('Rua Barão de Jaguara', '700', 'Centro', '13015-001', 'Campinas', 'SP') },
    { name: 'Loja Bairro Jovem Ltda', type: 'Company', document: '33014556000196', phone: '1332215566', tags: ['revenda'] },
    { name: 'Vinícius Santos', phone: '11992345606' },
    { name: 'Beatriz Almeida', phone: '11992345607', email: 'bia.almeida@exemplo.test', birthDate: '2000-01-25', marketing: true },
    { name: 'Pedro Henrique Silva', phone: '11992345608', tags: ['troca pendente'], notes: 'Trocar camiseta M por G quando chegar.' },
  ]);
}

// ---------------------------------------------------------------- 3. Pedidos (vendas)

async function loginAs(email) {
  const login = await new Api().call('POST', '/auth/login', { login: email, password: PASSWORD }, { allow: [400, 401] });
  return login.status === 200 ? new Api(login.data.accessToken) : null;
}

/** Cria o pedido já finalizado e aplica pagamentos ('all' = Pix do total), avanços de status e cancelamento. */
async function order(api, body, { pay = [], status = [], cancel } = {}) {
  const o = await api.post('/sales/orders', { place: true, ...body });
  for (const p of pay) await api.post(`/sales/orders/${o.id}/payments`, p === 'all' ? { method: 'Pix', amount: o.total } : { ...p, amount: p.amount ?? o.total });
  for (const s of status) await api.post(`/sales/orders/${o.id}/status`, { status: s });
  if (cancel) await api.post(`/sales/orders/${o.id}/cancel`, { reason: cancel });
  return o;
}

async function seedOrders(email, build) {
  const api = await loginAs(email);
  if (!api) return;
  const existing = await api.call('GET', '/sales/orders?pageSize=1', undefined, { allow: [403, 404] });
  if (existing.status !== 200) {
    console.log(`  • ${email}: módulo de vendas indisponível — pulando pedidos.`);
    return;
  }
  if (existing.data.totalCount > 0) {
    console.log(`  • ${email}: já tem pedidos — pulando.`);
    return;
  }
  const items = (await api.get('/catalog/items?pageSize=100')).items;
  const customers = (await api.get('/customers?pageSize=50')).items;
  const find = (text) => items.find((i) => i.name.toLowerCase().includes(text.toLowerCase()))?.id;
  const who = (text) => customers.find((c) => c.name.toLowerCase().includes(text.toLowerCase()))?.id ?? null;
  await build(api, find, who);
  console.log(`  • ${email}: pedidos criados.`);
}

async function pizzariaOrders(api, item, customer) {
  const augusta = { zipCode: '01304-001', street: 'Rua Augusta', number: '1500', complement: 'Apto 42', district: 'Consolação', city: 'São Paulo', state: 'SP', reference: 'Portaria 24h' };
  await order(api, { channel: 'Phone', serviceType: 'Delivery', customerId: customer('Ana Paula'), lines: [{ itemId: item('Calabresa'), quantity: 1 }, { itemId: item('Margherita'), quantity: 1 }, { itemId: item('Coca-Cola 2L'), quantity: 1 }], fees: [{ kind: 'Delivery', amount: 8 }], delivery: augusta, notes: 'Sem cebola na calabresa. Troco para R$ 200.' },
    { pay: [{ method: 'Cash', amount: null, received: 200 }], status: ['Confirmed', 'InPreparation', 'Ready', 'Dispatched', 'Delivered', 'Completed'] });
  await order(api, { channel: 'Pos', serviceType: 'Counter', lines: [{ itemId: item('Portuguesa'), quantity: 1 }, { itemId: item('Guaraná'), quantity: 2 }] }, { pay: ['all'], status: ['Completed'] });
  await order(api, { channel: 'Whatsapp', serviceType: 'Delivery', customerId: customer('Camila'), lines: [{ itemId: item('Quatro Queijos'), quantity: 1 }, { itemId: item('Petit'), quantity: 2 }], fees: [{ kind: 'Delivery', amount: 6 }], delivery: { ...augusta, street: 'Rua Oscar Freire', number: '320', complement: null, district: 'Jardim Paulista', zipCode: '01426-000' } },
    { pay: ['all'], status: ['Confirmed', 'InPreparation'] });
  await order(api, { channel: 'Phone', serviceType: 'Takeout', customerId: customer('Diego'), lines: [{ itemId: item('Frango com Catupiry'), quantity: 2 }, { itemId: item('Heineken'), quantity: 6 }] }, { status: ['Confirmed'] });
  await order(api, { channel: 'Pos', serviceType: 'DineIn', customerName: 'Mesa 7', lines: [{ itemId: item('Batata frita'), quantity: 1 }, { itemId: item('Heineken'), quantity: 3 }, { itemId: item('Pepperoni'), quantity: 1 }] },
    { pay: [{ method: 'CreditCard', amount: null, reference: 'NSU 004512' }], status: ['Ready'] });
  await order(api, { channel: 'Phone', serviceType: 'Delivery', customerId: customer('Exata'), lines: [{ itemId: item('Combo Família'), quantity: 2 }], discountPercent: 10, discountReason: 'Cliente empresa (pedido semanal)', delivery: { ...augusta, street: 'Rua Frei Caneca', number: '1000', complement: '5º andar', zipCode: '01307-002' } },
    { pay: [{ method: 'OnAccount', amount: null }], status: ['Completed'] });
  await order(api, { channel: 'Whatsapp', serviceType: 'Takeout', customerId: customer('Bruno'), lines: [{ itemId: item('Napolitana'), quantity: 1 }] }, { cancel: 'Cliente desistiu antes do preparo' });
  await order(api, { channel: 'Phone', serviceType: 'Delivery', customerId: customer('Eduarda'), lines: [{ itemId: item('Chocolate com Morango'), quantity: 1 }, { itemId: item('Suco'), quantity: 2 }], fees: [{ kind: 'Delivery', amount: 8 }], delivery: { ...augusta, street: 'Rua Bela Cintra', number: '1200', complement: null, zipCode: '01415-000' } });
}

async function lojaOrders(api, item, customer) {
  await order(api, { channel: 'Pos', serviceType: 'Counter', customerId: customer('Mariana'), lines: [{ itemId: item('Boné'), quantity: 1 }, { itemId: item('Mochila'), quantity: 1 }] },
    { pay: [{ method: 'CreditCard', amount: null, reference: 'Crédito 3x' }], status: ['Completed'] });
  await order(api, { channel: 'Pos', serviceType: 'Counter', lines: [{ itemId: item('Meia'), quantity: 2 }, { itemId: item('Cinto'), quantity: 1 }] },
    { pay: [{ method: 'Cash', amount: null, received: 200 }], status: ['Completed'] });
  await order(api, { channel: 'Phone', serviceType: 'Pickup', customerId: customer('Estilo Fino'), lines: [{ itemId: item('Óculos'), quantity: 4 }, { itemId: item('Cinto'), quantity: 3 }], discountAmount: 50, discountReason: 'Lojista parceiro' },
    { pay: [{ method: 'Pix', amount: 300 }] });
  await order(api, { channel: 'Whatsapp', serviceType: 'Shipping', customerId: customer('Fernanda'), lines: [{ itemId: item('Mochila'), quantity: 1 }], fees: [{ kind: 'Delivery', amount: 19.9, description: 'Frete PAC' }], delivery: { zipCode: '05406-050', street: 'Rua Teodoro Sampaio', number: '1020', complement: null, district: 'Pinheiros', city: 'São Paulo', state: 'SP', reference: null } },
    { pay: ['all'], status: ['Confirmed', 'Ready'] });
  await order(api, { channel: 'Pos', serviceType: 'Counter', customerId: customer('Pedro Henrique'), lines: [{ itemId: item('Óculos'), quantity: 1 }] }, { cancel: 'Troca registrada por engano' });
}

// ---------------------------------------------------------------- 4. Dados da unidade e orçamentos

/** Nome, CNPJ, endereço e contato da loja (aparecem no orçamento em PDF e nos recibos). Idempotente. */
async function companyProfile(email, profile) {
  const api = await loginAs(email);
  if (!api) return;
  const establishments = await api.get('/org/establishments');
  const main = establishments.find((e) => e.isHeadquarters) ?? establishments[0];
  if (!main) return;
  await api.put(`/org/establishments/${main.id}`, { taxRegime: 'SimplesNacional', stateRegistration: null, municipalRegistration: null, ...profile });
  console.log(`  • ${profile.name}: dados da unidade atualizados.`);
}

async function seedQuotes(email, build) {
  const api = await loginAs(email);
  if (!api) return;
  const existing = await api.call('GET', '/sales/quotes?pageSize=1', undefined, { allow: [403, 404] });
  if (existing.status !== 200 || existing.data.totalCount > 0) return;
  const items = (await api.get('/catalog/items?pageSize=100')).items;
  const customers = (await api.get('/customers?pageSize=50')).items;
  const find = (text) => items.find((i) => i.name.toLowerCase().includes(text.toLowerCase()))?.id;
  const who = (text) => customers.find((c) => c.name.toLowerCase().includes(text.toLowerCase()))?.id ?? null;
  await build(api, find, who);
  console.log(`  • ${email}: orçamentos criados.`);
}

async function pizzariaQuotes(api, item, customer) {
  await api.post('/sales/quotes', {
    customerId: customer('Exata'), lines: [{ itemId: item('Pizza Margherita'), quantity: 10 }, { itemId: item('Pizza Calabresa'), quantity: 10 }, { itemId: item('Coca-Cola 2L'), quantity: 12 }, { itemId: item('Pudim'), quantity: 20 }],
    discountAmount: 150, deliveryFee: 0, conditions: 'Confraternização de fim de ano (sexta, 19h). Entrega no escritório sem taxa. Pagamento: 50% na confirmação e 50% na entrega.', notes: '4 pizzas vegetarianas podem substituir as de calabresa sem custo.',
  });
  await api.post('/sales/quotes', { customerName: 'Buffet Alegria (aniversário)', customerPhone: '11977776666', lines: [{ itemId: item('Combo Família'), quantity: 6 }, { itemId: item('Guaraná'), quantity: 6 }], deliveryFee: 25, conditions: 'Sábado, entrega às 18h.' });
}

async function lojaQuotes(api, item, customer) {
  await api.post('/sales/quotes', {
    customerId: customer('Estilo Fino'), lines: [{ itemId: item('Óculos'), quantity: 10 }, { itemId: item('Boné'), quantity: 12 }, { itemId: item('Mochila'), quantity: 4 }],
    discountAmount: 120, deliveryFee: 45, conditions: 'Pagamento: 30/60 dias no boleto. Entrega em até 5 dias úteis após a aprovação.', notes: 'Cores sortidas conforme disponibilidade.',
  });
  await api.post('/sales/quotes', { customerId: customer('Bairro Jovem'), lines: [{ itemId: item('Meia'), quantity: 24 }, { itemId: item('Cinto'), quantity: 6 }], conditions: 'Pix com 5% de desconto adicional.' });
}

// ---------------------------------------------------------------- 5. Cupons

async function seedCoupons(email, list) {
  const api = await loginAs(email);
  if (!api) return;
  const existing = await api.call('GET', '/sales/coupons', undefined, { allow: [403, 404] });
  if (existing.status !== 200 || existing.data.length > 0) return;
  const until = new Date(Date.now() + 60 * 86400000).toISOString();
  for (const c of list) await api.post('/sales/coupons', { validUntil: until, isActive: true, channels: [], ...c });
  console.log(`  • ${email}: ${list.length} cupons criados.`);
}

// ---------------------------------------------------------------- Loja virtual (vitrine pública)

/**
 * Publica a loja virtual da empresa. Endereço local: http://<domínio>:3001 (o *.localhost resolve para 127.0.0.1).
 * Idempotente: configuração, tema e menus são "salvar"; banners, home e políticas só são criados se faltarem.
 */
async function seedStorefront(email, { config, theme, banners, blocks, menu, policies, shipping = [] }) {
  const api = await loginAs(email);
  if (!api) return console.log(`  • ${email}: não foi possível entrar — pulando.`);
  await api.put('/storefront', { type: 'Ecommerce', ...config });
  await api.put('/storefront/theme', { preset: 'Modern', backgroundColor: '#fafafa', textColor: '#1f2937', borderRadius: '12px', cardStyle: 'shadow', logoUrl: null, faviconUrl: null, customCss: null, ...theme });
  await api.put('/storefront/menus', { location: 'Header', name: 'Menu principal', itemsJson: JSON.stringify(menu) });

  if ((await api.get('/storefront/banners')).length === 0) {
    for (const [i, b] of banners.entries()) {
      await api.post('/storefront/banners', { mobileImageUrl: null, startsAt: null, endsAt: null, position: 'Hero', sortOrder: i, isActive: true, ...b });
    }
  }
  if (!(await api.get('/storefront/pages')).some((p) => p.slug === 'home')) {
    await api.post('/storefront/pages', {
      slug: 'home', title: 'Início', seoTitle: null, seoDescription: null, isPublished: true,
      blocks: blocks.map((b) => ({ subtitle: null, isVisible: true, ...b, settingsJson: JSON.stringify(b.settings ?? {}) })),
    });
  }
  if ((await api.get('/storefront/policies')).length === 0) await api.post('/storefront/policies/generate-defaults', policies);
  const storefrontId = (await api.get('/storefront')).id;
  if ((await api.get(`/ecommerce/shipping/rules?storefrontId=${storefrontId}`)).length === 0) {
    for (const rule of shipping) {
      await api.post('/ecommerce/shipping/rules', { storefrontId, startPostalCode: null, endPostalCode: null, minOrderAmount: null, ...rule });
    }
  }
  await api.post('/storefront/publish');
  console.log(`  • ${config.name}: loja publicada em http://${config.primaryDomain}:3001`);
}

// ---------------------------------------------------------------- Cardápio digital e delivery (F5)

/** Pedido público pelo domínio da loja (a empresa é resolvida pelo host, como no celular do cliente). */
async function publicMenuOrder(host, body) {
  const response = await fetch(`${API}/api/v1/public/menu/orders`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'X-Forwarded-Host': host },
    body: JSON.stringify({ idempotencyKey: randomUUID(), couponCode: null, notes: null, scheduledFor: null, changeFor: null, address: null, ...body }),
  });
  const text = await response.text();
  if (!response.ok) throw new Error(`POST /public/menu/orders → ${response.status}: ${text}`);
  return JSON.parse(text);
}

/**
 * Cardápio digital da pizzaria: horário (sempre aberto para gravar a qualquer hora), áreas de entrega por bairro e raio,
 * pizza meio a meio com preço por tamanho, almoço executivo só em dias úteis, entregador com app e pedidos no painel.
 * Idempotente: cada parte só é criada se ainda não existir.
 */
async function seedFoodservice(email, host) {
  const api = await loginAs(email);
  if (!api) return console.log(`  • ${email}: não foi possível entrar — pulando cardápio.`);
  const probe = await api.call('GET', '/foodservice/settings', undefined, { allow: [403, 404] });
  if (probe.status !== 200) return console.log(`  • ${email}: módulo de cardápio indisponível nesta API — pulando.`);

  const allDay = [0, 1, 2, 3, 4, 5, 6].flatMap((day) => [{ day, opens: '00:00', closes: '23:59' }, { day, opens: '23:59', closes: '00:00' }]);
  await api.put('/foodservice/settings', {
    acceptanceMode: 'Manual', prepTimeMinMinutes: 25, prepTimeMaxMinutes: 35, deliveryEnabled: true, pickupEnabled: true, minimumOrder: 30,
    allowScheduling: true, maxScheduleDays: 2, unacceptedAlertMinutes: 3, onlinePixEnabled: true, cashOnDeliveryEnabled: true, cardOnDeliveryEnabled: true,
    pixOnDeliveryEnabled: true, originLatitude: -23.5614, originLongitude: -46.6559, alertPhone: '11987650001', alertEmail: 'demo.pizzaria@orbe.test', hours: allDay,
  });

  const items = (await api.get('/catalog/items?pageSize=100')).items;
  const categories = await api.get('/catalog/categories');
  const catId = (name) => categories.find((c) => c.name === name)?.id;

  // Pizza meio a meio: tamanhos como variações e sabores com preço por tamanho (regra "pelo mais caro").
  if (!items.some((i) => i.name === 'Pizza Meio a Meio')) {
    const img = await uploadPhoto(api, 'Meio a Meio', 25, 'circle');
    const pizza = await api.post('/catalog/items', {
      type: 'Product', name: 'Pizza Meio a Meio', sku: 'PZ-MEIO', price: 0, unit: 'UN', categoryId: catId('Pizzas Salgadas'),
      shortDescription: 'Monte a sua: escolha o tamanho e até 4 sabores. Cobrada pelo sabor mais caro.', trackStock: false, channels: ['menu', 'pos'], images: [img], tags: ['mais pedido', 'novo'],
      fiscal: { ncm: '19059090', cest: null, cfop: '5102', origin: 0, taxCode: '102', serviceCode: null, cbsIbsClass: null },
    });
    const variants = await api.post(`/catalog/items/${pizza}/grid`, { attributes: [{ attribute: 'Tamanho', values: ['Broto (4 fatias)', 'Média (6 fatias)', 'Grande (8 fatias)', 'Família (12 fatias)'] }] });
    const size = (label) => variants.find((v) => v.label.includes(label)).id;
    const [broto, media, grande, familia] = [size('Broto'), size('Média'), size('Grande'), size('Família')];
    const flavor = (name, grandePrice, extra = 0) => ({
      id: randomUUID(), name, price: money(grandePrice * 0.55 + extra), linkedItemId: null, available: true,
      variantPrices: [{ variantId: media, price: money(grandePrice * 0.8) }, { variantId: grande, price: grandePrice }, { variantId: familia, price: money(grandePrice * 1.3) }],
    });
    const sabores = await api.post('/catalog/modifier-groups', {
      name: 'Sabores', min: 1, max: 4, allowRepeat: false, pricing: 'Highest', kind: 'PizzaFlavors',
      variantLimits: [{ variantId: broto, max: 1 }, { variantId: media, max: 2 }, { variantId: grande, max: 3 }, { variantId: familia, max: 4 }],
      options: [flavor('Margherita', 54.9), flavor('Calabresa', 56.9), flavor('Portuguesa', 62.9), flavor('Quatro Queijos', 66.9), flavor('Frango com Catupiry', 62.9), flavor('Camarão', 79.9), flavor('Vegetariana', 59.9)],
    });
    const groups = await api.get('/catalog/modifier-groups');
    const massa = groups.find((g) => g.name === 'Tipo de massa')?.id;
    const borda = groups.find((g) => g.name === 'Borda recheada')?.id;
    await api.put(`/catalog/items/${pizza}`, {
      type: 'Product', name: 'Pizza Meio a Meio', sku: 'PZ-MEIO', price: 0, unit: 'UN', categoryId: catId('Pizzas Salgadas'),
      shortDescription: 'Monte a sua: escolha o tamanho e até 4 sabores. Cobrada pelo sabor mais caro.', trackStock: false, channels: ['menu', 'pos'], images: [img], tags: ['mais pedido', 'novo'],
      modifierGroupIds: [sabores, massa, borda].filter(Boolean), fiscal: { ncm: '19059090', cest: null, cfop: '5102', origin: 0, taxCode: '102', serviceCode: null, cbsIbsClass: null },
    });
    console.log('  • Pizza Meio a Meio com 4 tamanhos e 7 sabores.');
  }

  // Almoço executivo: categoria que só aparece de segunda a sexta, das 11h às 15h (cardápio por horário).
  if (!categories.some((c) => c.name === 'Almoço executivo')) {
    const lunch = await api.post('/catalog/categories', { name: 'Almoço executivo', order: 10, isActive: true });
    for (const [name, price, hue] of [['Executivo de Frango', 29.9, 30], ['Executivo de Picanha', 39.9, 10], ['Executivo Vegetariano', 27.9, 110]]) {
      const img = await uploadPhoto(api, name, hue, 'square');
      await api.post('/catalog/items', { type: 'Product', name, price, costPrice: money(price * 0.4), unit: 'UN', categoryId: lunch, shortDescription: 'Arroz, feijão, salada e acompanhamento do dia.', trackStock: false, channels: ['menu', 'pos'], images: [img], tags: name.includes('Vegetariano') ? ['vegano'] : [] });
    }
    await api.post('/foodservice/menu-periods', { name: 'Almoço executivo', days: [1, 2, 3, 4, 5], starts: '11:00', ends: '15:00', categoryIds: [lunch], isActive: true });
    console.log('  • Almoço executivo (segunda a sexta, 11h–15h).');
  }

  if ((await api.get('/foodservice/delivery-areas')).length === 0) {
    const areas = [
      { name: 'Bela Vista e Consolação', kind: 'District', fee: 5, etaMinMinutes: 10, etaMaxMinutes: 20, districts: ['Bela Vista', 'Consolação', 'Cerqueira César'] },
      { name: 'Até 3 km', kind: 'Radius', fee: 6, etaMinMinutes: 15, etaMaxMinutes: 25, minKm: 0, maxKm: 3 },
      { name: '3 a 6 km', kind: 'Radius', fee: 9, etaMinMinutes: 20, etaMaxMinutes: 30, minKm: 3, maxKm: 6 },
      { name: '6 a 10 km', kind: 'Radius', fee: 14, etaMinMinutes: 30, etaMaxMinutes: 45, minKm: 6, maxKm: 10, minimumOrder: 60 },
    ];
    for (const [i, a] of areas.entries()) await api.post('/foodservice/delivery-areas', { minimumOrder: null, districts: null, minKm: null, maxKm: null, polygon: null, isActive: true, sortOrder: i, ...a });
    console.log('  • 4 áreas de entrega (bairros e faixas de 3, 6 e 10 km).');
  }

  if ((await api.get('/foodservice/couriers')).length === 0) {
    await addTeam(api, [{ name: 'Marcos Lima', email: 'marcos.entrega@orbe.test', role: 'courier', phone: '11976540003' }]);
    const members = await api.get('/identity/members');
    const marcos = members.find((m) => m.email === 'marcos.entrega@orbe.test');
    await api.post('/foodservice/couriers', { name: 'Marcos Lima', phone: '11976540003', vehicle: 'Moto Honda CG', userId: marcos?.userId ?? null, isActive: true });
    await api.post('/foodservice/couriers', { name: 'Bruna Alves', phone: '11976540004', vehicle: 'Bicicleta elétrica', userId: null, isActive: true });
    console.log('  • Entregadores Marcos (com app) e Bruna.');
  }

  // Pedidos de exemplo no painel (só se o painel ainda estiver vazio).
  const board = await api.get('/foodservice/orders?scope=day');
  if (board.length === 0) {
    const fresh = (await api.get('/catalog/items?pageSize=100')).items;
    const id = (name) => fresh.find((i) => i.name === name)?.id;
    const groups = await api.get('/catalog/modifier-groups');
    const massa = groups.find((g) => g.name === 'Tipo de massa');
    const borda = groups.find((g) => g.name === 'Borda recheada');
    const opt = (g, name) => ({ groupId: g.id, optionId: g.options.find((o) => o.name === name).id, quantity: 1 });
    const calabresa = { itemId: id('Pizza Calabresa'), variantId: null, quantity: 1, notes: 'Sem cebola', modifiers: [opt(massa, 'Tradicional'), opt(borda, 'Catupiry')] };
    const coca = { itemId: id('Coca-Cola 2L'), variantId: null, quantity: 1, notes: null, modifiers: [] };
    const margherita = { itemId: id('Pizza Margherita'), variantId: null, quantity: 1, notes: null, modifiers: [opt(massa, 'Fina e crocante')] };
    const address = { postalCode: '01310-200', street: 'Rua Haddock Lobo', number: '595', complement: 'Apto 82', district: 'Cerqueira César', city: 'São Paulo', state: 'SP', reference: 'Prédio azul' };

    await publicMenuOrder(host, { type: 'Delivery', lines: [calabresa, coca], customer: { name: 'Fernanda Rocha', phone: '11991234567' }, address, paymentMethod: 'CashOnDelivery', changeFor: 150, notes: 'Interfone 82' });
    const second = await publicMenuOrder(host, { type: 'Pickup', lines: [margherita], customer: { name: 'Paulo Henrique', phone: '11992345678' }, paymentMethod: 'CardOnDelivery' });
    await publicMenuOrder(host, { type: 'Delivery', lines: [margherita, coca], customer: { name: 'Juliana Costa', phone: '11993456789' }, address: { ...address, street: 'Alameda Santos', number: '1200', complement: null }, paymentMethod: 'OnlinePix' });
    const list = await api.get('/foodservice/orders');
    const pickup = list.find((o) => o.number === second.number);
    if (pickup) await api.post(`/foodservice/orders/${pickup.id}/accept`);
    console.log('  • 3 pedidos no painel: novo (dinheiro com troco), em preparo (retirada) e aguardando Pix.');
  }

  console.log(`  • Cardápio digital: http://${host}:3001/cardapio`);
}

// ---------------------------------------------------------------- PDV (F7)

/** PIN do dono para autorizar desconto/sangria acima do limite no PDV (demonstração). */
const SUPERVISOR_PIN = '2468';

/**
 * Caixas do PDV: cria os terminais (idempotente pelo nome) e define o PIN do dono, que autoriza
 * desconto acima do limite e sangria grande. O pareamento do aparelho é feito ao vivo no vídeo (código de uso único).
 */
async function seedPos(email, terminals) {
  const api = await loginAs(email);
  if (!api) return console.log(`  • ${email}: não foi possível entrar — pulando PDV.`);
  const probe = await api.call('GET', '/pos/terminals', undefined, { allow: [403, 404] });
  if (probe.status !== 200) return console.log(`  • ${email}: módulo PDV indisponível nesta API — pulando.`);
  for (const t of terminals) {
    if (!probe.data.some((x) => x.name === t.name)) await api.post('/pos/terminals', { id: null, name: t.name, establishmentId: null, settings: t.settings, isActive: true });
  }
  await api.call('PUT', '/me/pin', { currentPassword: PASSWORD, pin: SUPERVISOR_PIN }, { allow: [400, 409] });
  console.log(`  • ${email}: ${terminals.length} caixa(s) no PDV e PIN de supervisor do dono.`);
}

// ---------------------------------------------------------------- Salão e cozinha (F8)

/**
 * Salão da pizzaria: áreas e mesas com QR, praças (forno, cozinha e bar — o bar imprime no Caixa Balcão),
 * pedidos do QR com aprovação do garçom e duas mesas em uso (uma já pediu a conta). Idempotente.
 */
async function seedDining(email) {
  const api = await loginAs(email);
  if (!api) return console.log(`  • ${email}: não foi possível entrar — pulando salão.`);
  const probe = await api.call('GET', '/foodservice/areas', undefined, { allow: [403, 404] });
  if (probe.status !== 200) return console.log(`  • ${email}: módulo de salão indisponível nesta API — pulando.`);

  await api.put('/foodservice/dining/settings', { serviceFeePercent: 10, couvertPerPerson: 0, approveQrOrders: true, kdsWarnMinutes: 10, kdsLateMinutes: 20 });
  if (probe.data.length === 0) {
    const salao = await api.post('/foodservice/areas', { name: 'Salão', order: 0 });
    const varanda = await api.post('/foodservice/areas', { name: 'Varanda', order: 1 });
    for (let n = 1; n <= 12; n++) {
      await api.post('/foodservice/tables', { areaId: n <= 8 ? salao.id : varanda.id, number: String(n), seats: n % 3 === 0 ? 6 : 4 });
    }
  }

  const stations = await api.get('/foodservice/stations');
  if (stations.length === 0) {
    const categories = await api.get('/catalog/categories');
    const ids = (...names) => categories.filter((c) => names.includes(c.name)).map((c) => c.id);
    const terminals = await api.call('GET', '/pos/terminals', undefined, { allow: [403, 404] });
    const balcao = terminals.status === 200 ? terminals.data.find((t) => t.name === 'Caixa Balcão')?.id ?? null : null;
    await api.post('/foodservice/stations', { name: 'Forno', isDefault: true, showOnKds: true, categoryIds: ids('Pizzas Salgadas', 'Pizzas Doces') });
    await api.post('/foodservice/stations', { name: 'Cozinha', isDefault: false, showOnKds: true, categoryIds: ids('Porções', 'Sobremesas') });
    await api.post('/foodservice/stations', { name: 'Bar', isDefault: false, showOnKds: true, printTerminalId: balcao, categoryIds: ids('Bebidas') });
  }

  // Mesas em uso (só quando não há nenhuma conta aberta).
  const open = await api.get('/foodservice/tabs');
  if (open.length === 0) {
    const tables = await api.get('/foodservice/tables');
    const menu = await api.get('/foodservice/waiter/menu');
    const items = menu.categories.flatMap((c) => c.items).filter((i) => i.available && i.variants.length === 0 && i.modifierGroups.every((g) => g.min === 0));
    const pick = (text) => items.find((i) => i.name.includes(text)) ?? items[0];
    const line = (item, quantity, notes = null) => ({ clientId: crypto.randomUUID(), itemId: item.id, variantId: null, quantity, notes, modifiers: [] });
    const t3 = tables.find((t) => t.number === '3');
    const t7 = tables.find((t) => t.number === '7');
    const tab3 = await api.post('/foodservice/tabs', { tableId: t3.id, people: 2, customerName: null });
    await api.post(`/foodservice/tabs/${tab3.id}/items`, { items: [line(pick('Coca-Cola lata'), 2), line(pick('Batata frita'), 1, 'sem bacon')], send: true });
    const tab7 = await api.post('/foodservice/tabs', { tableId: t7.id, people: 4, customerName: 'Família Souza' });
    await api.post(`/foodservice/tabs/${tab7.id}/items`, { items: [line(pick('Guaraná'), 4), line(pick('Calabresa acebolada'), 1)], send: true });
    await api.post(`/foodservice/tabs/${tab7.id}/request-bill`);
  }
  // Ficha técnica das pizzas (baixa de insumos e CMV) e um item de encomenda.
  const recipes = await api.call('GET', '/foodservice/recipes', undefined, { allow: [403, 404] });
  if (recipes.status === 200 && recipes.data.length === 0) {
    const all = (await api.get('/catalog/items?pageSize=300')).items;
    const id = (name) => all.find((i) => i.name === name)?.id;
    const base = [
      { itemId: id('Muçarela'), quantity: 0.3, lossPercent: 0 },
      { itemId: id('Farinha de trigo 00'), quantity: 0.25, lossPercent: 5 },
      { itemId: id('Molho de tomate artesanal'), quantity: 0.12, lossPercent: 0 },
      { itemId: id('Caixa de pizza 35cm'), quantity: 1, lossPercent: 0 },
    ].filter((x) => x.itemId);
    for (const pizza of all.filter((i) => i.name.startsWith('Pizza ') && !i.name.includes('Doce'))) {
      const ingredients = pizza.name.includes('Calabresa') ? [...base, { itemId: id('Calabresa'), quantity: 0.2, lossPercent: 0 }].filter((x) => x.itemId) : base;
      await api.call('PUT', '/foodservice/recipes', { itemId: pizza.id, variantId: null, yield: 1, notes: 'Pizza grande 35 cm', deductStock: true, ingredients }, { allow: [400, 404] });
    }
    const pudim = id('Pudim de leite');
    if (pudim) await api.call('POST', '/foodservice/preorder-products', { itemId: pudim, leadTimeHours: 24, dailyCapacity: 8, depositPercent: 50 }, { allow: [400, 409] });
  }
  console.log(`  • ${email}: salão com 12 mesas (QR), praças Forno/Cozinha/Bar, 2 mesas em uso, fichas técnicas das pizzas e pudim por encomenda.`);
}

// ---------------------------------------------------------------- Agenda (F9): Barbearia Navalha de Ouro

const localIso = (daysAhead, hh, mm) => {
  // Horário de Brasília (UTC-3) → ISO em UTC.
  const d = new Date(Date.now() - 3 * 3600000);
  d.setUTCDate(d.getUTCDate() + daysAhead);
  d.setUTCHours(hh + 3, mm, 0, 0);
  return d.toISOString();
};

const PIGMENT_FORM = (serviceItemIds) => ({
  id: null,
  name: 'Ficha de pigmentação',
  sensitive: true,
  consentText: 'Autorizo a barbearia a guardar estas informações de saúde só para o meu atendimento.',
  serviceItemIds,
  questions: [
    { id: 'alergias', label: 'Tem alergia a algum produto ou tintura?', type: 'text', required: true, options: null },
    { id: 'pele', label: 'Tem alguma doença de pele na região (dermatite, psoríase)?', type: 'yesno', required: true, options: null },
    { id: 'tom', label: 'Tom desejado', type: 'choice', required: false, options: ['Natural', 'Médio', 'Marcado'] },
    { id: 'sensibilidade', label: 'Sensibilidade da pele (0 a 10)', type: 'scale', required: false, options: null },
    { id: 'assinatura', label: 'Assinatura', type: 'signature', required: true, options: null },
  ],
});

async function barbearia() {
  const api = await createCompany({ businessName: 'Barbearia Navalha de Ouro', profileCode: 'beauty_wellness', ownerName: 'Bruno Navalha', email: 'demo.barbearia@orbe.test', phone: '11987650005', slug: 'navalha-de-ouro' });
  if (!api) return;
  const probe = await api.call('GET', '/scheduling/professionals', undefined, { allow: [403, 404] });
  if (probe.status !== 200) return console.log('  • Barbearia: módulo de agenda indisponível nesta API — pulando.');
  if (probe.data.length > 0) return console.log('  • Barbearia Navalha de Ouro: já existe — pulando.');

  await addTeam(api, [{ name: 'Ana Recepção', email: 'ana.recepcao@orbe.test', role: 'attendant' }, { name: 'Diego Barbeiro', email: 'diego.barbeiro@orbe.test', role: 'professional' }]);
  const diegoUser = (await api.get('/identity/members')).find((m) => m.email === 'diego.barbeiro@orbe.test')?.userId ?? null;
  await api.put('/storefront', { name: 'Barbearia Navalha de Ouro', type: 'Ecommerce', primaryDomain: 'navalha.localhost', description: 'Barbearia clássica no centro. Agende online.' });
  await api.post('/storefront/publish');

  const services = [['Corte masculino', 50, 30, 10, 0], ['Barba completa', 35, 20, 10, 0], ['Corte + barba', 75, 50, 10, 30], ['Pigmentação de barba', 60, 40, 10, 50], ['Sobrancelha', 20, 15, 5, 0], ['Corte em domicílio', 90, 40, 0, 0, 30]];
  const ids = {};
  for (const [name, price, duration, buffer, deposit, travel] of services) {
    ids[name] = await api.post('/catalog/items', { type: 'Service', name, price, unit: 'UN', trackStock: false, channels: ['scheduling', 'pos'] });
    await api.put('/scheduling/services', { itemId: ids[name], durationMinutes: duration, bufferMinutes: buffer, depositPercent: deposit, onlineBooking: true, atHome: Boolean(travel), travelMinutes: travel ?? 0 });
  }

  // F9-BE-10: ficha sensível do serviço de pigmentação (o cliente responde pelo link da reserva).
  await api.call('POST', '/scheduling/forms', PIGMENT_FORM([ids['Pigmentação de barba']]), { allow: [403, 404] });

  // F9-BE-01: uma cadeira de pigmentação para dois barbeiros — só uma pigmentação por vez.
  const chair = await api.call('POST', '/scheduling/resources', { name: 'Cadeira de pigmentação', kind: 'Equipment' }, { allow: [404] });
  if (chair.status === 200) {
    await api.put('/scheduling/services', { itemId: ids['Pigmentação de barba'], durationMinutes: 40, bufferMinutes: 10, depositPercent: 50, onlineBooking: true, resourceIds: [chair.data.id] });
  }

  const week = (start, end) => [1, 2, 3, 4, 5].map((day) => ({ day, start, end })).concat([{ day: 6, start: '09:00', end: '14:00' }]);
  const bruno = await api.post('/scheduling/professionals', { name: 'Bruno (sênior)', commissionPercent: 40, hours: week('09:00', '19:00'), color: null });
  // F9-FE-07: o Diego entra com o próprio usuário e vê "Minha agenda".
  const diego = await api.post('/scheduling/professionals', { name: 'Diego', userId: diegoUser, commissionPercent: 35, hours: week('10:00', '20:00'), color: null });
  await api.put('/scheduling/settings', { slotStepMinutes: 10, minAdvanceMinutes: 60, maxDays: 30, pendingMinutes: 15, cancelHours: 4, noShowLimit: 2 });

  // Agenda de amanhã (e depois) com alguns clientes.
  const book = (day, h, m, service, professional, name, phone) =>
    api.call('POST', '/scheduling/appointments', { serviceItemId: ids[service], professionalId: professional.id, startAt: localIso(day, h, m), customerName: name, customerPhone: phone }, { allow: [400, 409] });
  for (let day = 1; day <= 3; day++) {
    await book(day, 10, 0, 'Corte masculino', bruno, 'Carlos Mendes', '11991110001');
    await book(day, 11, 0, 'Corte + barba', bruno, 'Rodrigo Alves', '11991110002');
    await book(day, 14, 30, 'Barba completa', diego, 'Felipe Souza', '11991110003');
    await book(day, 16, 0, 'Pigmentação de barba', diego, 'Marcos Lima', '11991110004');
  }

  await api.post('/scheduling/packages', { customerName: 'Carlos Mendes', customerPhone: '11991110001', serviceItemId: ids['Corte masculino'], name: 'Clube 10 cortes', total: 10, used: 3, expiresOn: null });
  console.log('  • Barbearia Navalha de Ouro: 6 serviços (1 a domicílio), 2 barbeiros, agenda dos próximos dias, pacote do Carlos e agendamento online em http://navalha.localhost:3001/agendar');
}

// ---------------------------------------------------------------- Turmas (F9-BE-11): Studio Equilíbrio Pilates

async function studio() {
  const api = await createCompany({ businessName: 'Studio Equilíbrio Pilates', profileCode: 'beauty_wellness', ownerName: 'Camila Equilíbrio', email: 'demo.pilates@orbe.test', phone: '11987650006', slug: 'equilibrio-pilates' });
  if (!api) return;
  const probe = await api.call('GET', '/scheduling/professionals', undefined, { allow: [403, 404] });
  if (probe.status !== 200) return console.log('  • Studio: módulo de agenda indisponível nesta API — pulando.');
  if (probe.data.length > 0) return console.log('  • Studio Equilíbrio Pilates: já existe — pulando.');

  await api.put('/storefront', { name: 'Studio Equilíbrio Pilates', type: 'Ecommerce', primaryDomain: 'pilates.localhost', description: 'Pilates em grupo pequeno. Reserve sua vaga.' });
  await api.post('/storefront/publish');

  const pilates = await api.post('/catalog/items', { type: 'Service', name: 'Pilates em grupo', price: 60, unit: 'UN', trackStock: false, channels: ['scheduling', 'pos'] });
  await api.put('/scheduling/services', { itemId: pilates, durationMinutes: 60, bufferMinutes: 0, depositPercent: 0, onlineBooking: false });
  const hours = [1, 2, 3, 4, 5, 6].map((day) => ({ day, start: '06:00', end: '21:00' }));
  const camila = await api.post('/scheduling/professionals', { name: 'Camila (instrutora)', commissionPercent: 30, hours, color: null });
  const room = await api.post('/scheduling/resources', { id: null, name: 'Sala de aparelhos', kind: 'Room' });

  // Grade: seg/qua/sex 7h e ter/qui 18h, 4 semanas, 6 vagas.
  const nextDay = (weekday) => {
    for (let i = 1; i <= 7; i++) {
      const d = new Date(Date.now() - 3 * 3600000 + i * 86400000);
      if (d.getUTCDay() === weekday) return i;
    }
    return 1;
  };
  const first = [];
  for (const [weekday, hour] of [[1, 7], [3, 7], [5, 7], [2, 18], [4, 18]]) {
    const created = await api.post('/scheduling/classes', { serviceItemId: pilates, professionalId: camila.id, resourceId: room.id, startAt: localIso(nextDay(weekday), hour, 0), durationMinutes: 60, capacity: 6, repeatWeeks: 4 });
    if (created.created.length > 0) first.push(created.created[0]);
  }

  // Alunos na primeira aula (uma lotada para mostrar a lista de espera).
  first.sort((a, b) => a.startAt.localeCompare(b.startAt));
  const students = ['Beatriz Lima', 'Carla Souza', 'Daniela Reis', 'Elisa Martins', 'Fernanda Alves', 'Gabriela Nunes', 'Helena Costa'];
  for (const [i, name] of students.entries()) {
    await api.call('POST', `/scheduling/classes/${first[0].id}/bookings`, { customerName: name, customerPhone: `1197777000${i}` }, { allow: [400, 409] });
  }
  if (first[1]) {
    for (const [i, name] of students.slice(0, 3).entries()) {
      await api.call('POST', `/scheduling/classes/${first[1].id}/bookings`, { customerName: name, customerPhone: `1197777000${i}` }, { allow: [400, 409] });
    }
  }
  await api.post('/scheduling/packages', { customerName: 'Beatriz Lima', customerPhone: '11977770000', serviceItemId: pilates, name: 'Plano 8 aulas', total: 8, used: 2, expiresOn: null });
  console.log('  • Studio Equilíbrio Pilates: grade de aulas (4 semanas), sala de aparelhos, alunos inscritos e lista de espera; reserva em http://pilates.localhost:3001/aulas');
}

// ---------------------------------------------------------------- Variação de serviço (RN-SCH-06): Pet Shop Patas & Cia

async function petshop() {
  const api = await createCompany({ businessName: 'Pet Shop Patas & Cia', profileCode: 'beauty_wellness', ownerName: 'Paula Patas', email: 'demo.petshop@orbe.test', phone: '11987650007', slug: 'patas-e-cia' });
  if (!api) return;
  const probe = await api.call('GET', '/scheduling/professionals', undefined, { allow: [403, 404] });
  if (probe.status !== 200) return console.log('  • Pet shop: módulo de agenda indisponível nesta API — pulando.');
  if (probe.data.length > 0) return console.log('  • Pet Shop Patas & Cia: já existe — pulando.');

  await api.put('/storefront', { name: 'Pet Shop Patas & Cia', type: 'Ecommerce', primaryDomain: 'pets.localhost', description: 'Banho e tosa com hora marcada.' });
  await api.post('/storefront/publish');

  // Banho e tosa por porte: preço e duração mudam com o tamanho do pet.
  const bath = await api.post('/catalog/items', { type: 'Service', name: 'Banho e tosa', price: 50, unit: 'UN', trackStock: false, channels: ['scheduling', 'pos'] });
  const grid = await api.post(`/catalog/items/${bath}/grid`, { attributes: [{ attribute: 'Porte', values: ['Pequeno', 'Médio', 'Grande'] }] });
  const sizes = { Pequeno: [50, 40], Médio: [70, 60], Grande: [100, 90] };
  const durations = [];
  for (const v of grid) {
    const size = Object.keys(sizes).find((k) => v.label.includes(k));
    if (!size) continue;
    await api.put(`/catalog/items/${bath}/variants/${v.id}`, { sku: null, barcode: null, price: sizes[size][0], isActive: true });
    durations.push({ variantId: v.id, minutes: sizes[size][1] });
  }
  await api.put('/scheduling/services', { itemId: bath, durationMinutes: 60, bufferMinutes: 10, depositPercent: 0, onlineBooking: true, variantDurations: durations });
  const hours = [1, 2, 3, 4, 5].map((day) => ({ day, start: '09:00', end: '18:00' })).concat([{ day: 6, start: '09:00', end: '13:00' }]);
  await api.post('/scheduling/professionals', { name: 'Carla (tosadora)', commissionPercent: 30, hours, color: null });
  console.log('  • Pet Shop Patas & Cia: banho e tosa por porte (P/M/G com preço e duração próprios); agendamento em http://pets.localhost:3001/agendar');
}

// ---------------------------------------------------------------- Ordem de serviço (F10)

/** Assistência técnica de celulares/notebooks: tipos de OS, peças com estoque e OS em várias etapas do fluxo. */
async function assistencia() {
  const api = await createCompany({ businessName: 'Assistência TecFix', profileCode: 'repair_shop', ownerName: 'Fábio Fix', email: 'demo.assistencia@orbe.test', phone: '11987650008', slug: 'tecfix' });
  if (!api) return;
  const probe = await api.call('GET', '/service-orders/types', undefined, { allow: [403, 404] });
  if (probe.status !== 200) return console.log('  • Assistência: módulo de OS indisponível nesta API — pulando.');
  if (probe.data.length > 0) return console.log('  • Assistência TecFix: já existe — pulando.');

  await api.put('/storefront', { name: 'Assistência TecFix', type: 'Ecommerce', primaryDomain: 'tecfix.localhost', description: 'Conserto de celulares e notebooks com orçamento pelo WhatsApp.' });
  await api.post('/storefront/publish');
  await addTeam(api, [{ name: 'Bruno Balcão', email: 'bruno.balcao@orbe.test', role: 'attendant' }]);

  const corrective = (await api.post('/service-orders/types', { name: 'Manutenção corretiva', requiresApproval: true, defaultDueDays: 3, warrantyDays: 90 })).id;
  await api.post('/service-orders/types', { name: 'Garantia', requiresApproval: false, defaultDueDays: 2, warrantyDays: 90 });
  const quick = (await api.post('/service-orders/types', { name: 'Balcão rápido', requiresApproval: false, defaultDueDays: 0, warrantyDays: 30 })).id;

  const service = (name, price) => api.post('/catalog/items', { type: 'Service', name, price, unit: 'UN', trackStock: false, channels: ['serviceorders', 'pos'] });
  const part = (name, price) => api.post('/catalog/items', { type: 'Product', name, sku: `TF-${randomUUID().slice(0, 6).toUpperCase()}`, price, unit: 'UN', trackStock: true, channels: ['serviceorders', 'pos'] });
  const diagnosis = await service('Diagnóstico', 60);
  const screenLabor = await service('Mão de obra — troca de tela', 120);
  const batteryLabor = await service('Mão de obra — troca de bateria', 80);
  const cleaning = await service('Limpeza interna e troca de pasta térmica', 150);
  const screenOriginal = await part('Tela iPhone 11 (original)', 650);
  const screenCompatible = await part('Tela iPhone 11 (compatível)', 380);
  const battery = await part('Bateria Galaxy S21', 220);
  const connector = await part('Conector de carga USB-C', 45);
  const locations = await api.get('/inventory/locations');
  const store = locations.find((l) => l.isDefault)?.id ?? locations[0]?.id;
  for (const [item, qty, cost] of [[screenOriginal, 2, 420], [screenCompatible, 4, 210], [battery, 3, 120], [connector, 10, 18]]) await stockIn(api, store, item, qty, cost);

  const [marina, rodrigo, julia, pedro] = await addCustomers(api, [
    { name: 'Marina Costa', phone: '11991230001', asset: { assetType: 'device', name: 'iPhone 11 preto', fields: { kind: 'Celular', make: 'Apple', model: 'iPhone 11', serial: '356789110000011' } } },
    { name: 'Rodrigo Alves', phone: '11991230002', asset: { assetType: 'device', name: 'Galaxy S21', fields: { kind: 'Celular', make: 'Samsung', model: 'S21', serial: '351234210000021' } } },
    { name: 'Júlia Ramos', phone: '11991230003', asset: { assetType: 'device', name: 'Notebook Dell Inspiron', fields: { kind: 'Notebook', make: 'Dell', model: 'Inspiron 15', serial: 'DL5X9K2' } } },
    { name: 'Pedro Lima', phone: '11991230004' },
  ]);
  const assetOf = async (id) => (await api.get(`/customers/${id}`)).assets[0]?.id ?? null;
  const open = (customerId, assetId, report, typeId = corrective, priority = 'Normal') => api.post('/service-orders', { typeId, customerId, assetId, report, priority });
  const add = (os, itemId, optionGroup = null) => api.post(`/service-orders/${os}/items`, { itemId, quantity: 1, optionGroup });
  const stage = (os, status) => api.post(`/service-orders/${os}/stage`, { status });

  // 1) Orçamento com opções (tela original × compatível) aguardando o cliente pelo link.
  const os1 = (await open(marina, await assetOf(marina), 'Caiu no chão, tela trincada e touch falhando no canto.')).id;
  await stage(os1, 'Diagnosing');
  await add(os1, diagnosis);
  await add(os1, screenOriginal, 'Tela');
  await add(os1, screenCompatible, 'Tela');
  await add(os1, screenLabor);
  const quoted = await api.post(`/service-orders/${os1}/quote`);

  // 2) Aprovada por telefone e em execução, com a bateria já aplicada (baixa no estoque).
  const os2 = (await open(rodrigo, await assetOf(rodrigo), 'Bateria descarrega em 2 horas e esquenta.', corrective, 'High')).id;
  await add(os2, battery);
  await add(os2, batteryLabor);
  const os2Items = (await api.post(`/service-orders/${os2}/quote`)).items.map((i) => i.id);
  await api.post(`/service-orders/${os2}/decision`, { approvedItemIds: os2Items, approvedBy: 'Rodrigo (telefone)' });
  await stage(os2, 'InProgress');
  const os2Part = (await api.get(`/service-orders/${os2}`)).items.find((i) => i.kind === 'Part');
  if (os2Part) await api.post(`/service-orders/${os2}/items/${os2Part.id}/apply`);

  // 3) Balcão rápido (sem aprovação) concluída: pronta para entregar e receber.
  const os3 = (await open(julia, await assetOf(julia), 'Notebook esquentando e desligando sozinho.', quick)).id;
  await add(os3, cleaning);
  await stage(os3, 'InProgress');
  await stage(os3, 'Completed');

  // 4) Recém-aberta com cadastro rápido do aparelho ainda por diagnosticar.
  await open(pedro, null, 'Celular não carrega, só com o cabo em certa posição.', corrective, 'Urgent');

  console.log(`  • Assistência TecFix: 3 tipos de OS, 4 OS no quadro; orçamento da Marina em http://tecfix.localhost:3001/orcamento/${quoted.quoteToken}`);
}

/** F10 (BE-03/06/07/10/12): checklists, contrato, armazenagem e chamado público na TecFix. Idempotente. */
async function assistenciaExtras() {
  const api = await loginAs('demo.assistencia@orbe.test');
  if (!api) return;
  const probe = await api.call('GET', '/service-orders/checklist-templates', undefined, { allow: [403, 404] });
  if (probe.status !== 200) return console.log('  • Assistência: checklists indisponíveis nesta API — pulando.');
  if (probe.data.length > 0) return console.log('  • Assistência TecFix: checklists e contrato já existem — pulando.');

  await api.post('/service-orders/checklist-templates', {
    name: 'Entrada do aparelho', stage: 'Entry', typeIds: [],
    fields: [
      { key: 'liga', label: 'Aparelho liga?', type: 'YesNo', required: true },
      { key: 'tela', label: 'Tela funciona (touch)?', type: 'YesNo', required: true },
      { key: 'avarias', label: 'Avarias visíveis', type: 'Damage', required: false },
      { key: 'acessorios', label: 'Acessórios deixados', type: 'Text', required: false },
      { key: 'fotos', label: 'Fotos do aparelho', type: 'Photo', required: false },
      { key: 'assinatura', label: 'Assinatura do cliente', type: 'Signature', required: true },
    ],
  });
  await api.post('/service-orders/checklist-templates', {
    name: 'Teste de saída', stage: 'Exit', typeIds: [],
    fields: [
      { key: 'carrega', label: 'Carrega normalmente?', type: 'YesNo', required: true },
      { key: 'chamada', label: 'Chamada e áudio ok?', type: 'YesNo', required: true },
      { key: 'obs', label: 'Observações do técnico', type: 'Text', required: false },
    ],
  });
  await api.put('/service-orders/settings', { storageGraceDays: 30, storageFeePerDay: 5, readyNotice: true, publicRequests: true });

  const customers = await api.get('/customers?q=Júlia&pageSize=1');
  const julia = customers.items[0];
  if (julia) {
    const start = new Date(Date.now() - 85 * 86_400_000).toISOString().slice(0, 10);
    await api.post('/service-orders/contracts', { name: 'Limpeza trimestral do notebook', customerId: julia.id, services: 'Limpeza interna e troca de pasta térmica', intervalMonths: 3, startDate: start, leadDays: 10, value: 120 });
    const n = await api.post('/service-orders/contracts/generate');
    console.log(`  • Assistência TecFix: contrato trimestral da Júlia (${n} OS preventiva gerada).`);
  }
  console.log('  • Assistência TecFix: checklists de entrada (com assinatura e avarias) e de saída; armazenagem R$ 5/dia após 30 dias; chamados em http://tecfix.localhost:3001/chamado');
}

/** F10 campo (BE-09/FE-06): técnico de campo com visita hoje e OS atribuída na TecFix. Idempotente. */
async function assistenciaCampo() {
  const api = await loginAs('demo.assistencia@orbe.test');
  if (!api) return;
  const probe = await api.call('GET', `/service-orders/visits?from=${encodeURIComponent(new Date(Date.now() - 30 * 86_400_000).toISOString())}&to=${encodeURIComponent(new Date(Date.now() + 30 * 86_400_000).toISOString())}`, undefined, { allow: [403, 404] });
  if (probe.status !== 200) return console.log('  • Assistência: visitas indisponíveis nesta API — pulando.');
  if (probe.data.length > 0) return console.log('  • Assistência TecFix: técnico e visitas já existem — pulando.');

  const roles = await api.get('/identity/roles');
  const roleId = roles.find((r) => r.name === 'Técnico de campo')?.id
    ?? (await api.post('/identity/roles', { name: 'Técnico de campo', permissions: ['serviceorders.own.read', 'serviceorders.own.write', 'files.files.write', 'catalog.items.read', 'customers.customers.read'] }));
  await api.post('/identity/members', { name: 'Tiago Técnico', email: 'tiago.tecnico@orbe.test', phone: null, password: PASSWORD, roleIds: [roleId] }, { allow: [409] });
  const tiago = (await api.get('/identity/members')).find((m) => m.email === 'tiago.tecnico@orbe.test');
  if (!tiago) return;

  const orders = await api.get('/service-orders');
  const rodrigo = orders.find((o) => o.customerName === 'Rodrigo Alves');
  if (rodrigo) await api.put(`/service-orders/${rodrigo.id}`, { diagnosis: 'Bateria estufada; troca necessária.', technicianUserId: tiago.userId, priority: 'High', dueAt: rodrigo.dueAt, serviceAddress: null });
  const preventive = orders.find((o) => o.customerName === 'Júlia Ramos' && o.status === 'Open');
  if (preventive) {
    await api.put(`/service-orders/${preventive.id}`, { diagnosis: null, technicianUserId: tiago.userId, priority: 'Normal', dueAt: preventive.dueAt, serviceAddress: 'Rua Augusta, 1500 — conj. 42, São Paulo' });
    const start = new Date();
    start.setHours(start.getHours() < 16 ? 16 : start.getHours() + 1, 0, 0, 0);
    await api.post(`/service-orders/${preventive.id}/visits`, { technicianUserId: tiago.userId, startAt: start.toISOString(), durationMinutes: 90, address: null });
  }
  console.log('  • Assistência TecFix: técnico de campo tiago.tecnico@orbe.test (app em /minhas-os) com visita hoje na Rua Augusta e a OS do Rodrigo atribuída.');
}

// ---------------------------------------------------------------- CRM (F11)

/** CRM de demonstração: cashback na Moda Urbana, cartão de selos na barbearia, funil e contatos na TecFix. Idempotente. */
async function crmDemo() {
  const loja = await loginAs('demo.modaurbana@orbe.test');
  if (loja) {
    const probe = await loja.call('GET', '/crm/segments', undefined, { allow: [403, 404] });
    if (probe.status !== 200) return console.log('  • CRM indisponível nesta API — pulando.');
    if (probe.data.length === 0) {
      await loja.put('/crm/loyalty/program', { type: 'Cashback', active: true, cashbackPercent: 5, pointsPerReal: 1, pointValue: 0.05, expirationDays: 180, minimumRedeem: 10, excludedItemIds: [] });
      await loja.post('/crm/segments', { name: 'Clientes em risco', filter: { classes: ['AtRisk', 'Lost'] } });
      const vip = await loja.post('/crm/segments', { name: 'Compraram 2+ vezes (WhatsApp)', filter: { minOrders: 2, consent: 'marketing_whatsapp' } });
      await loja.post('/crm/campaigns', { name: 'Volta às compras — 10% off', segmentId: vip.id, channel: 'WhatsApp', message: 'Oi {nome}! Sentimos sua falta: use o cupom {cupom} e ganhe 10% na próxima compra.', couponCode: 'BEMVINDO10' });
      const n = await loja.post('/crm/metrics/refresh');
      console.log(`  • Moda Urbana: cashback de 5% ligado, 2 segmentos e campanha em rascunho (${n} clientes com indicadores).`);
    } else console.log('  • Moda Urbana: CRM já configurado — pulando.');
  }

  const barbearia = await loginAs('demo.barbearia@orbe.test');
  if (barbearia && (await barbearia.get('/crm/stamp-cards')).length === 0) {
    const items = (await barbearia.get('/catalog/items?pageSize=50')).items.filter((i) => i.type === 'Service' && /corte/i.test(i.name)).map((i) => i.id);
    if (items.length > 0) await barbearia.post('/crm/stamp-cards', { name: 'Cartão fidelidade', itemIds: items, required: 10, reward: '1 corte grátis' });
    const rules = (await barbearia.get('/catalog/items?pageSize=50')).items.filter((i) => i.type === 'Service').slice(0, 1).map((i) => ({ itemId: i.id, itemName: i.name, days: 21 }));
    await barbearia.put('/crm/settings', { marketingIntervalDays: 3, quietStartHour: 21, quietEndHour: 8, surveyEnabled: true, surveyDelayHours: 2, surveyCooldownDays: 30, attributionDays: 7, returnRules: rules });
    console.log('  • Barbearia: cartão "10 cortes = 1 grátis", retorno sugerido em 21 dias e NPS 2 h depois do atendimento.');
  }

  const tecfix = await loginAs('demo.assistencia@orbe.test');
  if (tecfix && (await tecfix.get('/crm/leads')).length === 0) {
    for (const lead of [
      { name: 'Carla Mendes', phone: '11981110001', source: 'instagram', message: 'Vocês trocam tela de iPad?' },
      { name: 'Escritório Alfa', phone: '1132220002', company: 'Alfa Contábil', source: 'site', message: 'Contrato de manutenção para 12 notebooks.' },
    ]) await tecfix.post('/crm/leads', lead);
    const customers = (await tecfix.get('/customers?q=Rodrigo&pageSize=1')).items;
    if (customers[0]) {
      const deal = await tecfix.post('/crm/deals', { title: 'Troca de 5 baterias da frota', customerId: customers[0].id, value: 1500, source: 'indicação' });
      await tecfix.post('/crm/activities', { type: 'Call', title: 'Ligar para fechar a proposta', customerId: customers[0].id, dealId: deal.id, dueAt: new Date(Date.now() - 3600_000).toISOString() });
    }
    console.log('  • Assistência TecFix: 2 contatos novos, 1 negócio no funil e uma ligação vencida em "Hoje"; formulário em http://tecfix.localhost:3001/contato');
  }
}

// ---------------------------------------------------------------- Fiscal em homologação (F6)

/**
 * Fiscal de demonstração: só ambiente de homologação com o provedor SIMULADO (nada vai para a SEFAZ).
 * Configura regime, IE e certificado fictícios, aplica os presets (Simples + CBS/IBS 2026), liga a NFC-e automática
 * no PDV e no cardápio e emite notas de teste dos pedidos concluídos. Idempotente.
 */
async function seedFiscal(email, { stateRegistration, certificateDays, accountantEmail, autoIssue }) {
  const api = await loginAs(email);
  if (!api) return console.log(`  • ${email}: não foi possível entrar — pulando fiscal.`);
  const probe = await api.call('GET', '/fiscal/config', undefined, { allow: [403, 404] });
  if (probe.status !== 200) return console.log(`  • ${email}: módulo fiscal indisponível nesta API — pulando.`);
  const config = probe.data;
  const expires = new Date(Date.now() + certificateDays * 86_400_000).toISOString();
  await api.put('/fiscal/config', {
    establishmentId: null, regime: 'SimplesNacional', stateCode: 'SP', stateRegistration, municipalRegistration: '12345678', municipalServiceCode: '01.07',
    certificateExpiresAt: expires, certificateSubject: 'CERTIFICADO DE TESTE (homologação)', cscId: '1', cscToken: config.cscTokenLast4 ? null : 'CSC-HOMOLOGACAO-0000',
    accountantEmail, simulateSefazOutage: false, series: config.series, autoIssue,
  });
  await api.post('/fiscal/rules/presets');

  const docs = await api.get('/fiscal/documents?pageSize=1');
  if (docs.totalCount === 0) {
    const orders = (await api.get('/sales/orders?pageSize=50')).items.filter((o) => o.status === 'Completed' && o.paymentStatus === 'Paid');
    let issued = 0;
    for (const o of orders.slice(0, 6)) {
      const r = await api.call('POST', `/fiscal/orders/${o.id}/issue`, { type: 'Nfce' }, { allow: [400, 404, 409] });
      if (r.status === 200) issued++;
    }
    console.log(`  • ${email}: ${issued} NFC-e de teste enfileiradas (homologação).`);
  }
  console.log(`  • ${email}: fiscal em homologação (certificado de teste vence em ${certificateDays} dias).`);
}

// ---------------------------------------------------------------- main

const health = await fetch(`${API}/health/ready`).catch(() => null);
if (!health?.ok) {
  console.error(`API indisponível em ${API}. Suba a API e rode as migrações antes (ver docs/RELATORIO-NOITE.md).`);
  process.exit(1);
}
console.log(`Criando empresas de demonstração em ${API}…`);
await pizzaria();
await loja();
console.log('\n🧾 Pedidos');
await seedOrders('demo.pizzaria@orbe.test', pizzariaOrders);
await seedOrders('demo.modaurbana@orbe.test', lojaOrders);
console.log('\n🏢 Unidades e orçamentos');
await companyProfile('demo.pizzaria@orbe.test', {
  name: 'Pizzaria Bella Napoli', document: '45723174000110', phone: '1132550101', email: 'contato@bellanapoli.test',
  address: { zipCode: '01310-200', street: 'Avenida Paulista', number: '1578', complement: 'Loja 3', district: 'Bela Vista', city: 'São Paulo', state: 'SP', cityIbgeCode: '3550308' },
});
await companyProfile('demo.modaurbana@orbe.test', {
  name: 'Moda Urbana Store', document: '27865757000102', phone: '1130620202', email: 'atendimento@modaurbana.test',
  address: { zipCode: '05422-001', street: 'Rua dos Pinheiros', number: '640', complement: null, district: 'Pinheiros', city: 'São Paulo', state: 'SP', cityIbgeCode: '3550308' },
});
await seedQuotes('demo.pizzaria@orbe.test', pizzariaQuotes);
await seedQuotes('demo.modaurbana@orbe.test', lojaQuotes);
console.log('\n🏷️  Cupons');
await seedCoupons('demo.pizzaria@orbe.test', [
  { code: 'PRIMEIRAPIZZA', kind: 'Percent', value: 15, maxDiscount: 20, firstPurchaseOnly: true, maxUsesPerCustomer: 1, description: '15% na primeira compra (até R$ 20)' },
  { code: 'FRETEGRATIS', kind: 'FreeShipping', value: 0, minimumOrder: 80, description: 'Entrega grátis acima de R$ 80' },
  { code: 'NAPOLI10', kind: 'Amount', value: 10, minimumOrder: 60, maxUses: 100, description: 'R$ 10 off acima de R$ 60' },
]);
await seedCoupons('demo.modaurbana@orbe.test', [
  { code: 'BEMVINDO10', kind: 'Percent', value: 10, firstPurchaseOnly: true, maxUsesPerCustomer: 1, description: '10% na primeira compra' },
  { code: 'BLACKFRIDAY', kind: 'Percent', value: 20, maxDiscount: 100, minimumOrder: 150, maxUses: 200, description: 'Black Friday: 20% (até R$ 100)' },
]);
console.log('\n🛍️  Lojas virtuais');
await seedStorefront('demo.pizzaria@orbe.test', {
  config: {
    name: 'Pizzaria Bella Napoli', primaryDomain: 'bellanapoli.localhost', whatsAppNumber: '5511932550101',
    description: 'Pizza napolitana de fermentação natural, assada no forno a lenha. Entrega em toda a Bela Vista.',
    defaultSeoTitle: 'Pizzaria Bella Napoli — Pizza no forno a lenha', defaultSeoDescription: 'Peça pizzas, porções e sobremesas com entrega rápida.',
  },
  theme: { primaryColor: '#c62828', secondaryColor: '#2e7d32', accentColor: '#fbbf24', fontFamily: 'Poppins' },
  menu: [{ label: 'Cardápio', url: '/busca' }, { label: 'Pizzas', url: '/c/pizzas-salgadas' }, { label: 'Bebidas', url: '/c/bebidas' }],
  banners: [
    { title: 'Terça da Pizza: 20% off', subtitle: 'Toda terça, em todas as pizzas salgadas.', imageUrl: '/demo/pizzaria-1.svg', linkUrl: '/c/pizzas-salgadas', buttonText: 'Ver pizzas' },
    { title: 'Combo Família', subtitle: '2 pizzas grandes + refrigerante 2L.', imageUrl: '/demo/pizzaria-2.svg', linkUrl: '/busca?q=combo', buttonText: 'Quero o combo' },
  ],
  blocks: [
    { type: 'BannerCarousel', title: null },
    { type: 'FeaturedProducts', title: 'Mais pedidas', subtitle: 'As favoritas da casa', settings: { limit: 8 } },
    { type: 'CategoryShowcase', title: 'Cardápio' },
    { type: 'Faq', title: 'Perguntas frequentes', settings: { items: [
      { question: 'Qual o tempo de entrega?', answer: 'Entre 35 e 50 minutos, dependendo do bairro.' },
      { question: 'Vocês têm opção sem glúten?', answer: 'Sim, a massa sem glúten é uma das opções de massa (complemento).' },
      { question: 'Quais formas de pagamento?', answer: 'Pix, cartão na entrega e dinheiro (com troco).' },
    ] } },
    { type: 'WhatsAppCta', title: 'Peça pelo WhatsApp', subtitle: 'Atendimento das 18h às 23h30.' },
  ],
  policies: { companyName: 'Pizzaria Bella Napoli', cnpj: '45.723.174/0001-10', email: 'contato@bellanapoli.test' },
  shipping: [
    { name: 'Retirar no balcão', type: 'StorePickup', price: 0, estimatedDays: 0 },
    { name: 'Entrega na região (até 50 min)', type: 'PostalCodeRange', price: 8, estimatedDays: 0, startPostalCode: '01000-000', endPostalCode: '05999-999' },
  ],
});
await seedStorefront('demo.modaurbana@orbe.test', {
  config: {
    name: 'Moda Urbana Store', primaryDomain: 'modaurbana.localhost', whatsAppNumber: '5511930620202',
    description: 'Streetwear e básicos de qualidade. Troca fácil em até 7 dias.',
    defaultSeoTitle: 'Moda Urbana Store — Streetwear e básicos', defaultSeoDescription: 'Camisetas, moletons, calças e tênis com entrega para todo o Brasil.',
  },
  theme: { primaryColor: '#263238', secondaryColor: '#ffb300', accentColor: '#ffb300', fontFamily: 'Montserrat', borderRadius: '4px' },
  menu: [{ label: 'Novidades', url: '/busca' }, { label: 'Camisetas', url: '/c/camisetas' }, { label: 'Tênis', url: '/c/tenis' }],
  banners: [
    { title: 'Black Friday: 30% em tênis', subtitle: 'Só na loja online, até 30/11.', imageUrl: '/demo/moda-1.svg', linkUrl: '/c/tenis', buttonText: 'Aproveitar' },
    { title: 'Leve 3 camisetas, pague 2', subtitle: 'Monte seu kit com as cores da estação.', imageUrl: '/demo/moda-2.svg', linkUrl: '/c/camisetas', buttonText: 'Ver camisetas' },
  ],
  blocks: [
    { type: 'BannerCarousel', title: null },
    { type: 'CategoryShowcase', title: 'Compre por categoria' },
    { type: 'ProductGrid', title: 'Novidades', subtitle: 'Acabou de chegar', settings: { limit: 12 } },
    { type: 'WhatsAppCta', title: 'Dúvida no tamanho?', subtitle: 'Nossa equipe ajuda você a escolher pelo WhatsApp.' },
  ],
  policies: { companyName: 'Moda Urbana Store', cnpj: '27.865.757/0001-02', email: 'atendimento@modaurbana.test' },
  shipping: [
    { name: 'PAC', type: 'PostalCodeRange', price: 15.9, estimatedDays: 7, startPostalCode: '00000-000', endPostalCode: '99999-999' },
    { name: 'Sedex', type: 'PostalCodeRange', price: 24.9, estimatedDays: 2, startPostalCode: '00000-000', endPostalCode: '99999-999' },
    { name: 'Frete grátis (compras acima de R$ 299)', type: 'FreeAboveAmount', price: 0, estimatedDays: 7, minOrderAmount: 299 },
    { name: 'Retirar na loja (Pinheiros)', type: 'StorePickup', price: 0, estimatedDays: 0 },
  ],
});
console.log('\n🛵 Cardápio digital e delivery');
await seedFoodservice('demo.pizzaria@orbe.test', 'bellanapoli.localhost');
console.log('\n🧾 Fiscal (homologação, provedor simulado)');
await seedFiscal('demo.pizzaria@orbe.test', { stateRegistration: '110042490114', certificateDays: 25, accountantEmail: 'contador.pizzaria@orbe.test', autoIssue: [{ channel: 'Pos', type: 'Nfce' }, { channel: 'Menu', type: 'Nfce' }] });
await seedFiscal('demo.modaurbana@orbe.test', { stateRegistration: '110042490115', certificateDays: 300, accountantEmail: 'contador.modaurbana@orbe.test', autoIssue: [{ channel: 'Pos', type: 'Nfce' }] });
console.log('\n🧮 PDV (frente de caixa)');
await seedPos('demo.pizzaria@orbe.test', [{ name: 'Caixa Balcão', settings: { paperWidth: 80, openDrawer: true, quickMode: false, issueNfce: true, cashLimit: 500, discountLimitPercent: 10 } }]);
await seedPos('demo.modaurbana@orbe.test', [
  { name: 'Caixa 1', settings: { paperWidth: 80, openDrawer: true, quickMode: false, issueNfce: true, cashLimit: 1000, discountLimitPercent: 10 } },
  { name: 'Caixa 2 (tablet)', settings: { paperWidth: 58, openDrawer: false, quickMode: false, issueNfce: true, cashLimit: 800, discountLimitPercent: 5 } },
]);
console.log('\n🍽️  Salão e cozinha');
await seedDining('demo.pizzaria@orbe.test');
console.log('\n💈 Agenda (barbearia)');
await barbearia();
console.log('\n🧘 Turmas (studio de pilates)');
await studio();
console.log('\n🐶 Variação de serviço (pet shop)');
await petshop();
await assistencia();
await assistenciaExtras();
await assistenciaCampo();
await crmDemo();
console.log('\n✅ Pronto. Acessos em infra/scripts/demo/README.md');
