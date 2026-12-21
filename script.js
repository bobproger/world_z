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

  // Checkout sheet
  const sheet = $("#sheet");
  let current = null;
  const open = key => {
    current = key;
    const p = cfg.products[key] || {};
    $("#sTitle").textContent = p.title || "";
    $("#sPrice").textContent = p.price || "";
    sheet.classList.add("open");
    sheet.setAttribute("aria-hidden", "false");
    document.body.classList.add("lock");
  };
  const close = () => {
    sheet.classList.remove("open");
    sheet.setAttribute("aria-hidden", "true");
    document.body.classList.remove("lock");
  };
  $$(".buy").forEach(b => b.addEventListener("click", () => open(b.dataset.product)));
  $$("[data-close]").forEach(el => el.addEventListener("click", close));
  document.addEventListener("keydown", e => { if (e.key === "Escape") close(); });

  $("#form").addEventListener("submit", e => {
    e.preventDefault();
    const fd = new FormData(e.target);
    const p = cfg.products[current] || {};
    if (!p.payUrl) { toast("Оплата пока не подключена. Добавьте ссылку в config.js"); return; }
    window.location.href = p.payUrl
      .replace("{email}", encodeURIComponent(fd.get("email")))
      .replace("{name}", encodeURIComponent(fd.get("name")));
  });

  // Footer links
  $$("[data-doc]").forEach(a => {
    const href = cfg.docs[a.dataset.doc];
    if (href) { a.href = href; a.target = "_blank"; a.rel = "noopener"; return; }
    a.addEventListener("click", e => { e.preventDefault(); toast("Ссылка пока не добавлена в config.js"); });
  });
}
