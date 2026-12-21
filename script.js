(() => {
  const cfg = window.SHOP_CONFIG || { products: {}, docs: {} };
  const $ = (s, el = document) => el.querySelector(s);
  const $$ = (s, el = document) => [...el.querySelectorAll(s)];

  // Year
  $("#year").textContent = new Date().getFullYear();

  // Mobile menu
  $("#burger").addEventListener("click", () => document.body.classList.toggle("menu-open"));
  $$("#navLinks a").forEach(a => a.addEventListener("click", () => document.body.classList.remove("menu-open")));

  // Nav shadow on scroll
  const nav = $(".nav");
  const onScroll = () => nav.classList.toggle("scrolled", window.scrollY > 10);
  window.addEventListener("scroll", onScroll, { passive: true });
  onScroll();

  // Reveal on scroll
  const io = new IntersectionObserver(entries => {
    entries.forEach(e => {
      if (e.isIntersecting) { e.target.classList.add("in"); io.unobserve(e.target); }
    });
  }, { threshold: 0.12 });
  $$(".reveal").forEach((el, i) => { el.style.transitionDelay = `${(i % 4) * 70}ms`; io.observe(el); });

  // Counters
  $$("[data-count]").forEach(el => {
    const target = +el.dataset.count;
    const start = performance.now();
    const tick = now => {
      const p = Math.min((now - start) / 1400, 1);
      el.textContent = Math.round(target * (1 - Math.pow(1 - p, 3)));
      if (p < 1) requestAnimationFrame(tick);
    };
    requestAnimationFrame(tick);
  });

  // Tabs
  $$(".tab-btn").forEach(btn => btn.addEventListener("click", () => {
    $$(".tab-btn").forEach(b => b.classList.remove("active"));
    $$(".tab-panel").forEach(p => p.classList.remove("active"));
    btn.classList.add("active");
    $("#" + btn.dataset.tab).classList.add("active");
  }));

  // Countdown to end of day (resets daily)
  const pad = n => String(n).padStart(2, "0");
  const updateTimer = () => {
    const now = new Date();
    const end = new Date(now); end.setHours(23, 59, 59, 999);
    let d = Math.max(0, Math.floor((end - now) / 1000));
    $("#h").textContent = pad(Math.floor(d / 3600));
    $("#m").textContent = pad(Math.floor((d % 3600) / 60));
    $("#s").textContent = pad(d % 60);
  };
  updateTimer(); setInterval(updateTimer, 1000);

  // Toast
  const toast = msg => {
    const t = $("#toast");
    t.textContent = msg; t.classList.add("show");
    clearTimeout(t._t); t._t = setTimeout(() => t.classList.remove("show"), 3500);
  };

  // Checkout modal
  const modal = $("#modal");
  let current = null;
  const openModal = key => {
    current = key;
    const p = cfg.products[key] || {};
    $("#mTitle").textContent = p.title || "Продукт";
    $("#mPrice").textContent = p.price || "";
    modal.classList.add("open");
    modal.setAttribute("aria-hidden", "false");
    setTimeout(() => $("#checkoutForm input[name=name]").focus(), 200);
  };
  const closeModal = () => { modal.classList.remove("open"); modal.setAttribute("aria-hidden", "true"); };

  $$(".buy").forEach(b => b.addEventListener("click", () => openModal(b.dataset.product)));
  $$("[data-close]").forEach(el => el.addEventListener("click", closeModal));
  document.addEventListener("keydown", e => e.key === "Escape" && closeModal());

  $("#checkoutForm").addEventListener("submit", e => {
    e.preventDefault();
    const fd = new FormData(e.target);
    const p = cfg.products[current] || {};
    if (!p.payUrl) {
      toast("Оплата ещё не подключена — добавьте ссылку в config.js");
      return;
    }
    const url = p.payUrl
      .replace("{email}", encodeURIComponent(fd.get("email")))
      .replace("{name}", encodeURIComponent(fd.get("name")));
    window.location.href = url;
  });

  // Docs links
  $$("[data-doc]").forEach(a => a.addEventListener("click", e => {
    const href = cfg.docs[a.dataset.doc];
    if (href) { a.href = href; return; }
    e.preventDefault();
    toast("Документ ещё не добавлен — укажите ссылку в config.js");
  }));
})();
