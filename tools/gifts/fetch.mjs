// Докачивает официальные анимации подарков, которых ещё нет в public/art, и делает из них картинки.
// npm run gifts — берёт список из public/catalog.js. Коллекционные подарки: t.me/nft/<id>, обычные: эмодзи Telegram.
import { execFileSync } from 'node:child_process';
import { access, mkdtemp, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { GIFTS } from '../../public/catalog.js';

const EMOJI = {
  TgHeart: '5283228279988309088', TgBear: '5280598054901145762', TgGift: '5280615440928758599', TgRose: '5280947338821524402',
  TgCake: '5280659198055572187', TgBouquet: '5280774333243873175', TgRocket: '5283080528818360566', TgTrophy: '5280769763398671636',
  TgRing: '5280651583078556009', TgDiamond: '5280922999241859582', TgChampagne: '5451905784734574339',
};
const art = process.argv[2] ?? join(import.meta.dirname, '../../public/art');
const wait = (ms) => new Promise((r) => setTimeout(r, ms));
async function link(id) {
  if (EMOJI[id]) return (await (await fetch(`https://t.me/i/emoji/${EMOJI[id]}.json`)).json()).emoji;
  const html = await (await fetch(`https://t.me/nft/${id}`)).text();
  return html.match(/srcset="(https:\/\/[^"]+\.tgs[^"]*)"/)?.[1].replaceAll('&amp;', '&');
}
const dir = await mkdtemp(join(tmpdir(), 'gifts-'));
let n = 0;
for (const { id } of GIFTS) {
  if (await access(join(art, `${id}.webp`)).then(() => true, () => false)) continue;
  // Telegram отдаёт пустые страницы, если спрашивать чаще раза в пару секунд.
  if (n++) await wait(1800);
  const url = await link(id);
  if (!url) { console.error(`${id}: страница пустая, повторите позже`); process.exitCode = 1; continue; }
  await writeFile(join(dir, `${id}.tgs`), Buffer.from(await (await fetch(url)).arrayBuffer()));
}
if (n) execFileSync('node', [join(import.meta.dirname, 'render.mjs'), dir, art], { stdio: 'inherit' });
await rm(dir, { recursive: true });
console.log(n ? `Обработано подарков: ${n}` : 'Все картинки на месте');
