/**
 * Оплата корзины Z Food через Lava.top (Cloudflare Worker).
 *
 * Сайт отправляет сюда состав корзины, email и способ оплаты.
 * Worker сам считает сумму по ценам ниже (покупатель не может её подменить),
 * для ₽ и € пересчитывает её по курсу Lava.top, создаёт счёт и
 * возвращает ссылку на оплату. Ничего не сохраняет.
 *
 *   POST /        { email, items: {id: qty}, method, fullName? } → { paymentUrl }
 *   GET  /rates   → { RUB, EUR }  курсы для показа суммы в корзине
 *
 * Настройки в Cloudflare (Settings → Variables and Secrets):
 *   LAVA_API_KEY  — секрет: API-ключ Lava.top
 *   LAVA_OFFER_ID — (необязательно) ID оффера, если поменяете продукт
 */

// Цены в $ — должны совпадать с SHOP.items в index.html
const PRICES = {
  burger: 10, cheese: 10, hotdog: 10, wrap: 10,
  fries: 10, nuggets: 10, cola: 5, ice: 10,
};

// Способы оплаты, проверенные на аккаунте Lava.top
const METHODS = {
  card:       { currency: "USD", paymentProvider: "UNLIMIT", paymentMethod: "CARD" },
  applepay:   { currency: "USD", paymentProvider: "UNLIMIT", paymentMethod: "APPLE_PAY" },
  paypal:     { currency: "USD", paymentProvider: "PAYPAL" },
  stripe:     { currency: "USD", paymentProvider: "STRIPE", paymentMethod: "STRIPE" },
  checkout:   { currency: "USD", paymentProvider: "UNLIMIT", paymentMethod: "CHECKOUT_PAGE" },
  pix:        { currency: "USD", paymentProvider: "UNLIMIT", paymentMethod: "PIX" },
  card_rub:   { currency: "RUB", paymentProvider: "SMART_GLOCAL", paymentMethod: "CARD" },
  sbp:        { currency: "RUB", paymentProvider: "SMART_GLOCAL", paymentMethod: "SBP" },
  sepa:       { currency: "EUR", paymentProvider: "UNLIMIT", paymentMethod: "SEPATRANSFER" },
  ideal:      { currency: "EUR", paymentProvider: "UNLIMIT", paymentMethod: "IDEAL" },
  mbway:      { currency: "EUR", paymentProvider: "UNLIMIT", paymentMethod: "MBWAY" },
  bancontact: { currency: "EUR", paymentProvider: "UNLIMIT", paymentMethod: "BANCONTACT", needsName: true },
};

const ALLOWED_ORIGINS = ["https://bobproger.github.io"];
const RETURN_URL = "https://bobproger.github.io/world_z/";
// Оффер продукта «БУРГЕР МАГАЗИН» с ценой по запросу через API
const OFFER_ID = "e6538225-3601-4931-8ae3-d1524190def3";
const LAVA = "https://gate.lava.top";

const cors = origin => ({
  "Access-Control-Allow-Origin": ALLOWED_ORIGINS.includes(origin) ? origin : ALLOWED_ORIGINS[0],
  "Access-Control-Allow-Methods": "GET, POST, OPTIONS",
  "Access-Control-Allow-Headers": "Content-Type",
  "Vary": "Origin",
});
const json = (data, status, origin) =>
  new Response(JSON.stringify(data), { status, headers: { "Content-Type": "application/json", ...cors(origin) } });

// Курс берётся из цен любого вашего продукта с фиксированной ценой в Lava.top
let rateCache = null;
async function getRates(env) {
  if (rateCache && Date.now() - rateCache.at < 10 * 60 * 1000) return rateCache.rates;
  const res = await fetch(`${LAVA}/api/v2/products?feedVisibility=ALL`, {
    headers: { "Accept": "application/json", "X-Api-Key": env.LAVA_API_KEY },
  });
  const data = await res.json();
  for (const p of data.items || []) {
    for (const o of p.offers || []) {
      const by = Object.fromEntries((o.prices || []).map(x => [x.currency, x.amount]));
      if (by.USD > 0 && by.RUB > 0 && by.EUR > 0) {
        const rates = { RUB: by.RUB / by.USD, EUR: by.EUR / by.USD };
        rateCache = { at: Date.now(), rates };
        return rates;
      }
    }
  }
  throw new Error("no rates");
}
const convert = (usd, currency, rates) =>
  currency === "USD" ? usd
  : currency === "RUB" ? Math.ceil(usd * rates.RUB)
  : Math.ceil(usd * rates.EUR * 100) / 100;

export default {
  async fetch(request, env) {
    const origin = request.headers.get("Origin") || "";
    const url = new URL(request.url);
    if (request.method === "OPTIONS") return new Response(null, { headers: cors(origin) });

    if (request.method === "GET" && url.pathname === "/rates") {
      try { return json(await getRates(env), 200, origin); }
      catch { return json({ error: "Курс недоступен" }, 502, origin); }
    }
    if (request.method !== "POST") return json({ error: "Используйте POST" }, 405, origin);
    if (!ALLOWED_ORIGINS.includes(origin)) return json({ error: "Запрос не с сайта магазина" }, 403, origin);

    let body;
    try { body = await request.json(); } catch { return json({ error: "Неверный запрос" }, 400, origin); }

    const email = String(body.email || "").trim();
    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email) || email.length > 200) return json({ error: "Проверьте email" }, 400, origin);

    const method = METHODS[body.method || "card"];
    if (!method) return json({ error: "Выберите способ оплаты" }, 400, origin);
    const fullName = String(body.fullName || "").trim().slice(0, 256);
    if (method.needsName && !fullName) return json({ error: "Для этого способа укажите имя и фамилию" }, 400, origin);

    let total = 0, count = 0;
    for (const [id, qty] of Object.entries(body.items || {})) {
      const q = Number(qty);
      if (!(id in PRICES) || !Number.isInteger(q) || q < 1 || q > 50) return json({ error: "Неверный состав корзины" }, 400, origin);
      total += PRICES[id] * q;
      count += q;
    }
    if (!count) return json({ error: "Корзина пуста" }, 400, origin);
    if (count > 100) return json({ error: "Слишком большой заказ" }, 400, origin);

    let amount = total;
    if (method.currency !== "USD") {
      try { amount = convert(total, method.currency, await getRates(env)); }
      catch { return json({ error: "Не удалось получить курс. Выберите оплату в $." }, 502, origin); }
    }

    const { needsName, ...pay } = method;
    const res = await fetch(`${LAVA}/api/v3/invoice`, {
      method: "POST",
      headers: { "Content-Type": "application/json", "Accept": "application/json", "X-Api-Key": env.LAVA_API_KEY },
      body: JSON.stringify({
        email,
        offerId: env.LAVA_OFFER_ID || OFFER_ID,
        ...pay,
        amount,
        ...(fullName ? { fullName } : {}),
        buyerLanguage: "RU",
        successful_return_url: RETURN_URL + "?paid=1",
        failure_return_url: RETURN_URL,
        cancel_return_url: RETURN_URL,
      }),
    });
    const data = await res.json().catch(() => ({}));
    if (!res.ok || !data.paymentUrl) {
      const msg = /too small/i.test(data.error || "") ? "Сумма слишком мала для этого способа. Добавьте ещё что-нибудь или выберите другой способ."
        : /Restricted/i.test(data.error || "") ? "Этот способ сейчас недоступен. Выберите другой."
        : res.status >= 500 ? "Платёжный сервис Lava.top сейчас не отвечает. Попробуйте через несколько минут."
        : "Не удалось создать платёж. Попробуйте ещё раз.";
      return json({ error: msg }, 502, origin);
    }
    return json({ paymentUrl: data.paymentUrl, total, amount, currency: method.currency }, 200, origin);
  },
};
