# Оплата корзины Z Food

`lava-checkout.js` — маленький сервер (Cloudflare Worker). Он получает корзину с сайта,
сам считает сумму по своим ценам и создаёт счёт в Lava.top ровно на эту сумму.
API-ключ хранится только в Cloudflare, на сайте и в GitHub его нет.

## 1. Продукт в Lava.top

1. В кабинете Lava.top: «Создать» → «Цифровой продукт», название, например «Заказ Z Food».
2. В блоке стоимости включите **«Цена по запросу через API»** и сохраните.
3. ID оффера этого продукта подставит Claude (через API), или его можно взять из ответа
   `GET https://gate.lava.top/api/v2/products?feedVisibility=ALL`.

## 2. Cloudflare Worker (бесплатно)

1. Зарегистрируйтесь на dash.cloudflare.com.
2. Workers & Pages → Create → Worker → Deploy (создастся пустой).
3. Edit code → вставьте весь `lava-checkout.js` → Deploy.
4. Settings → Variables and Secrets:
   - `LAVA_API_KEY` — тип **Secret**, значение: API-ключ Lava.top;
   - `LAVA_OFFER_ID` — ID оффера из шага 1.
5. Скопируйте адрес воркера (вида `https://имя.ваш-ник.workers.dev`).

## 3. Сайт

В `shop/index.html` впишите адрес воркера в `checkoutApi: "..."`.

Цены меняются в двух местах: `SHOP.items` в `shop/index.html` (что видит покупатель)
и `PRICES` в `worker/lava-checkout.js` (сколько реально спишется).
