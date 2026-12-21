/*
 * НАСТРОЙКИ МАГАЗИНА
 *
 * payUrl — ссылка на оплату товара из платёжного сервиса
 * (Lemon Squeezy, Gumroad, Lava.top — см. README.md).
 * Пока ссылка пустая, кнопка оплаты покажет уведомление.
 *
 * {email} и {name} в ссылке заменятся на данные покупателя.
 * Например, для Lemon Squeezy:
 *   https://ВАШ-МАГАЗИН.lemonsqueezy.com/buy/XXXX?checkout[email]={email}&checkout[name]={name}
 * Для Gumroad:
 *   https://ВАШ-НИК.gumroad.com/l/XXXX?email={email}
 */
window.SHOP_CONFIG = {
  products: {
    manual:  { title: "Мануал",            price: "$19",  payUrl: "" },
    trading: { title: "Трейдинг",          price: "$129", payUrl: "" },
    ai:      { title: "Нейросети",         price: "$89",  payUrl: "" },
    content: { title: "Контент",           price: "$89",  payUrl: "" },
    bundle:  { title: "Комплект: всё вместе", price: "$199", payUrl: "" },
  },
  docs: {
    offer: "",    // ссылка на публичную оферту
    privacy: "",  // ссылка на политику конфиденциальности
    support: "",  // например https://t.me/ваш_ник
  },
};
