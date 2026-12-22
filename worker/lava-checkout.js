/**
 * Оплата корзины Z Food через Lava.top (Cloudflare Worker).
 *
 * Сайт отправляет сюда состав корзины и email покупателя.
 * Worker сам считает сумму по ценам ниже (покупатель не может её подменить),
 * создаёт счёт в Lava.top на эту сумму и возвращает ссылку на оплату.
 * Ничего не сохраняет.
 *
 * Настройки в Cloudflare (Settings → Variables and Secrets):
 *   LAVA_API_KEY  — секрет: API-ключ Lava.top
 *   LAVA_OFFER_ID — (необязательно) ID оффера, если поменяете продукт
 */

// Цены должны совпадать с SHOP.items в index.html
const PRICES = {
  burger: 10, cheese: 10, hotdog: 10, wrap: 10,
  fries: 10, nuggets: 10, cola: 5, ice: 10,
};
const ALLOWED_ORIGINS = ["https://bobproger.github.io"];
const RETURN_URL = "https://bobproger.github.io/world_z/";
// Оффер продукта «БУРГЕР МАГАЗИН» с ценой по запросу через API
const OFFER_ID = "e6538225-3601-4931-8ae3-d1524190def3";

const cors = origin => ({
  "Access-Control-Allow-Origin": ALLOWED_ORIGINS.includes(origin) ? origin : ALLOWED_ORIGINS[0],
  "Access-Control-Allow-Methods": "POST, OPTIONS",
  "Access-Control-Allow-Headers": "Content-Type",
  "Vary": "Origin",
});
const json = (data, status, origin) =>
  new Response(JSON.stringify(data), { status, headers: { "Content-Type": "application/json", ...cors(origin) } });

export default {
  async fetch(request, env) {
    const origin = request.headers.get("Origin") || "";
    if (request.method === "OPTIONS") return new Response(null, { headers: cors(origin) });
    if (request.method !== "POST") return json({ error: "Используйте POST" }, 405, origin);
    if (!ALLOWED_ORIGINS.includes(origin)) return json({ error: "Запрос не с сайта магазина" }, 403, origin);

    let body;
    try { body = await request.json(); } catch { return json({ error: "Неверный запрос" }, 400, origin); }

    const email = String(body.email || "").trim();
    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email) || email.length > 200) return json({ error: "Проверьте email" }, 400, origin);

    let total = 0, count = 0;
    for (const [id, qty] of Object.entries(body.items || {})) {
      const q = Number(qty);
      if (!(id in PRICES) || !Number.isInteger(q) || q < 1 || q > 50) return json({ error: "Неверный состав корзины" }, 400, origin);
      total += PRICES[id] * q;
      count += q;
    }
    if (!count) return json({ error: "Корзина пуста" }, 400, origin);
    if (count > 100) return json({ error: "Слишком большой заказ" }, 400, origin);

    const res = await fetch("https://gate.lava.top/api/v3/invoice", {
      method: "POST",
      headers: { "Content-Type": "application/json", "Accept": "application/json", "X-Api-Key": env.LAVA_API_KEY },
      body: JSON.stringify({
        email,
        offerId: env.LAVA_OFFER_ID || OFFER_ID,
        currency: "USD",
        amount: total,
        buyerLanguage: "RU",
        successful_return_url: RETURN_URL + "?paid=1",
        failure_return_url: RETURN_URL,
        cancel_return_url: RETURN_URL,
      }),
    });
    const data = await res.json().catch(() => ({}));
    if (!res.ok || !data.paymentUrl) return json({ error: "Не удалось создать платёж. Попробуйте ещё раз." }, 502, origin);
    return json({ paymentUrl: data.paymentUrl, total }, 200, origin);
  },
};
