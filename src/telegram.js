// Всё, что связано с Telegram: проверка входа, ответы бота, первичная настройка.
import { hex, hmac } from '../public/engine.js';

const INIT_MAX_AGE = 86_400; // секунд
const same = (a, b) => {
  if (a.length !== b.length) return false;
  let d = 0;
  for (let i = 0; i < a.length; i++) d |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return d === 0;
};

// Проверяет подпись initData по документации Telegram Mini Apps. Возвращает пользователя или null.
export function checkInitData(initData, token, now = Date.now() / 1000) {
  const q = new URLSearchParams(initData);
  const hash = q.get('hash') ?? '';
  q.delete('hash');
  const text = [...q].map(([k, v]) => `${k}=${v}`).sort().join('\n');
  if (!same(hex(hmac(hmac('WebAppData', token), text)), hash)) return null;
  const age = now - Number(q.get('auth_date'));
  if (!(age < INIT_MAX_AGE && age > -300)) return null;
  try {
    const user = JSON.parse(q.get('user'));
    return Number.isSafeInteger(user?.id) ? { ...user, start: q.get('start_param') ?? '' } : null;
  } catch { return null; }
}

export const webhookSecret = (token) => hex(hmac(token, 'giftlaces-webhook')).slice(0, 48);
export const checkWebhook = (request, token) => same(request.headers.get('x-telegram-bot-api-secret-token') ?? '', webhookSecret(token));

const ABOUT = 'GiftLaces — игры и кейсы с подарками на внутренние монеты. Шансы видны до ставки, каждый раунд можно проверить. Монеты бесплатные: их нельзя купить или вывести. 18+';

// Ответ бота возвращается прямо в теле вебхука, отдельный запрос к Telegram не нужен.
export async function onUpdate(update, env, origin, hub) {
  const m = update.message;
  if (!m?.text || m.chat.type !== 'private') return null;
  const [cmd, ...args] = m.text.trim().split(/\s+/);
  const open = (text, path = '/') => ({ text, web_app: { url: origin + path } });
  const say = (text, rows) => ({ method: 'sendMessage', chat_id: m.chat.id, text, ...(rows && { reply_markup: { inline_keyboard: rows } }) });
  const admin = env.ADMIN_ID && String(m.from.id) === String(env.ADMIN_ID);

  switch (cmd.split('@')[0]) {
    case '/start': {
      const ref = /^ref_[a-z0-9]{1,12}$/.test(args[0] ?? '') ? `/?ref=${args[0]}` : '/';
      return say(`Привет, ${m.from.first_name}! 🎀\n\n${ABOUT}\n\nНа старте — 1000 монет, каждый день — бонус и бесплатный кейс.`,
        [[open('🎁 Играть', ref)], [open('📦 Кейсы', '/?go=cases'), open('⭐ Бонусы', '/?go=bonuses')], [open('🛡 Честная игра', '/?go=fair')]]);
    }
    case '/fair':
      return say('До ставки вы видите хеш сида сервера, поэтому подменить итог потом нельзя. Когда вы меняете сид, старый раскрывается, и любой раунд можно пересчитать прямо в приложении.', [[open('Проверить раунд', '/?go=fair')]]);
    case '/promo': {
      if (!admin) break;
      const [code, coins, uses] = [args[0]?.toUpperCase(), Number(args[1]), Number(args[2])];
      if (!/^[A-Z0-9_-]{3,24}$/.test(code ?? '') || !(coins >= 1 && coins <= 1e6 && Number.isInteger(coins)) || !(Number.isInteger(uses) && uses >= 1)) return say('Формат: /promo КОД МОНЕТЫ АКТИВАЦИИ\nНапример: /promo LACES 500 100\nКод — латиницей.');
      await hub.promoCreate(code, coins, uses);
      return say(`Промокод ${code}: +${coins} монет, активаций: ${uses}.`);
    }
    case '/stats': {
      if (!admin) break;
      const s = await hub.stats();
      return say(`Игроков из Telegram: ${s.players}\nГостей: ${s.guests}\nНовых за сутки: ${s.today}\nСейчас онлайн: ${s.online}`);
    }
  }
  return say(ABOUT, [[open('🎁 Открыть GiftLaces')]]);
}

// Подключает вебхук, команды и кнопку меню. Повторный запуск безопасен.
export async function setup(env, origin, hub) {
  const api = async (method, body) => {
    const r = await fetch(`https://api.telegram.org/bot${env.BOT_TOKEN}/${method}`, { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(body ?? {}) });
    const j = await r.json();
    if (!j.ok) throw new Error(`${method}: ${j.description}`);
    return j.result;
  };
  const me = await api('getMe');
  await api('setWebhook', { url: `${origin}/tg`, secret_token: webhookSecret(env.BOT_TOKEN), allowed_updates: ['message'] });
  await api('setMyCommands', { commands: [{ command: 'start', description: 'Открыть GiftLaces' }, { command: 'fair', description: 'Как проверить честность' }] });
  await api('setChatMenuButton', { menu_button: { type: 'web_app', text: 'Играть', web_app: { url: `${origin}/` } } });
  await api('setMyDescription', { description: ABOUT });
  await api('setMyShortDescription', { short_description: 'Игры и кейсы с подарками на бесплатные монеты. 18+' });
  await hub.meta('bot', me.username);
  return me.username;
}
