{
  const cfg = window.SHOP_CONFIG || { products: {}, docs: {} };
  const $ = s => document.querySelector(s);
  const $$ = s => [...document.querySelectorAll(s)];

  $("#year").textContent = new Date().getFullYear();

  // Menu (phone)
  const burger = $("#burger");
  burger.addEventListener("click", () => {
    const open = document.body.classList.toggle("menu");
    burger.setAttribute("aria-expanded", open);
  });
  $$("#links a").forEach(a => a.addEventListener("click", () => document.body.classList.remove("menu")));

  // Program
  const modules = {
    trading: [
      ["Как устроен рынок", "Биржи, инструменты, терминал"],
      ["Свечи и уровни", "Читаем график и находим тренд"],
      ["Индикаторы и объёмы", "Что работает, а что только мешает"],
      ["Риск-менеджмент", "Размер позиции и стоп-лосс"],
      ["Психология", "Дисциплина и торговый журнал"],
      ["Своя система", "Собираем правила входа и выхода"],
    ],
    ai: [
      ["Какую нейросеть выбрать", "ChatGPT, Claude, Midjourney и другие"],
      ["Промпты", "Структура запроса, роли, примеры"],
      ["Тексты", "Посты, письма, сценарии"],
      ["Картинки и видео", "Генерация и доработка"],
      ["Автоматизация", "Ассистенты для рутинных задач"],
      ["Заработок на навыке", "Услуги, фриланс, свои продукты"],
    ],
    content: [
      ["Ниша и профиль", "Позиционирование и упаковка"],
      ["Идеи и сценарии", "Как удержать зрителя первые 3 секунды"],
      ["Съёмка на телефон", "Свет, звук, кадр"],
      ["Монтаж в CapCut", "От базы до трендовых приёмов"],
      ["Алгоритмы и аналитика", "Что смотреть в статистике"],
      ["Монетизация", "Реклама, продукты, коллаборации"],
    ],
    manual: [
      ["Основы", "Понятия и термины"],
      ["Инструкции", "Пошагово по каждому инструменту"],
      ["Ошибки новичков", "И как их избежать"],
      ["Чек-листы и шаблоны", "Готовые таблицы для работы"],
      ["Что дальше", "Ресурсы для развития"],
    ],
  };
  const esc = s => s.replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
  const showTab = key => {
    $$("#seg button").forEach(b => {
      const on = b.dataset.tab === key;
      b.classList.toggle("on", on);
      b.setAttribute("aria-selected", on);
    });
    $("#modules").innerHTML = modules[key]
      .map(([t, d]) => `<li><b>${esc(t)}</b><span>${esc(d)}</span></li>`).join("");
  };
  $$("#seg button").forEach(b => b.addEventListener("click", () => showTab(b.dataset.tab)));
  $$(".tile a[data-tab]").forEach(a => a.addEventListener("click", () => showTab(a.dataset.tab)));
  showTab("trading");

  // Toast
  const toast = msg => {
    const t = $("#toast");
    t.textContent = msg;
    t.classList.add("show");
    clearTimeout(t.timer);
    t.timer = setTimeout(() => t.classList.remove("show"), 3200);
  };

  // «Купить» ведёт сразу на страницу продукта в Lava.top:
  // почту покупатель вводит там, сайт ничего не сохраняет.
  $$(".buy").forEach(b => {
    const p = cfg.products[b.dataset.product] || {};
    if (p.payUrl) { b.href = p.payUrl; b.target = "_blank"; b.rel = "noopener"; return; }
    b.addEventListener("click", e => { e.preventDefault(); toast("Оплата пока не подключена"); });
  });

  // Footer links
  $$("[data-doc]").forEach(a => {
    const href = cfg.docs[a.dataset.doc];
    if (href) { a.href = href; a.target = "_blank"; a.rel = "noopener"; return; }
    a.addEventListener("click", e => { e.preventDefault(); toast("Ссылка пока не добавлена в config.js"); });
  });
}
