/*
 * НАСТРОЙКИ МАГАЗИНА
 *
 * payUrl — ссылка на страницу продукта в Lava.top.
 * Кнопка «Купить» ведёт прямо туда: почту покупатель вводит
 * на странице оплаты Lava.top, сайт ничего не сохраняет.
 */
window.SHOP_CONFIG = {
  products: {
    trading: { title: "Трейдинг",  payUrl: "https://app.lava.top/products/44878d24-6e16-42ce-b48b-2107b248567e" },
    ai:      { title: "Нейросети", payUrl: "https://app.lava.top/products/c9aea8e5-d4f7-41a2-93b9-532a7de926be" },
    content: { title: "Контент",   payUrl: "https://app.lava.top/products/09c7ca55-3c77-474a-9516-f9eb65dbd7af" },
    manual:  { title: "Мануал",    payUrl: "https://app.lava.top/products/40a530b3-ab53-433e-b943-75c8740a0561" },
  },
  docs: {
    offer: "",    // ссылка на публичную оферту
    privacy: "",  // ссылка на политику конфиденциальности
    support: "",  // например https://t.me/ваш_ник
  },
};
