# Оплата корзины Z Food

`lava-checkout.js` — маленький сервер (Cloudflare Worker). Он получает корзину с сайта,
сам считает сумму по своим ценам и создаёт счёт в Lava.top ровно на эту сумму.
API-ключ хранится только в Cloudflare, на сайте и в GitHub его нет.

Продукт в Lava.top уже подключён: «БУРГЕР МАГАЗИН» с ценой по запросу через API.

## Запуск на Cloudflare (бесплатно, ~5 минут)

1. Зарегистрируйтесь на dash.cloudflare.com.
2. Слева «Workers & Pages» → «Create» → «Create Worker» (Hello World) → «Deploy».
3. «Edit code» → удалите всё → вставьте весь `lava-checkout.js` → «Deploy».
4. Назад к воркеру → «Settings» → «Variables and Secrets» → «Add»:
   тип **Secret**, имя `LAVA_API_KEY`, значение — API-ключ Lava.top → «Deploy».
5. Скопируйте адрес воркера сверху (вида `https://имя.ваш-ник.workers.dev`) и пришлите.

## Цены

Цены меняются в двух местах: `SHOP.items` в `index.html` (что видит покупатель)
и `PRICES` в `worker/lava-checkout.js` (сколько реально спишется).
