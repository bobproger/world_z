// Подарки и кейсы. Цены в монетах. Картинки лежат в /art/<id>.webp.
export const RARITY = {
  common: { name: 'Обычный', color: '#7f8bb3' },
  rare: { name: 'Редкий', color: '#4d8dff' },
  epic: { name: 'Эпический', color: '#9b5cff' },
  legendary: { name: 'Легендарный', color: '#ffbf3a' },
  mythic: { name: 'Мифический', color: '#ff5fa8' },
};

const g = (id, name, price, rarity) => ({ id, name, price, rarity });
export const GIFTS = [
  g('candy', 'Карамелька', 15, 'common'),
  g('cookie', 'Печенье', 25, 'common'),
  g('clover', 'Клевер', 35, 'common'),
  g('mushroom', 'Мухомор', 50, 'common'),
  g('balloon', 'Шарик', 75, 'common'),
  g('donut', 'Пончик', 100, 'common'),
  g('lollipop', 'Леденец', 140, 'common'),
  g('bell', 'Колокольчик', 200, 'rare'),
  g('cupcake', 'Капкейк', 280, 'rare'),
  g('cherry', 'Вишенки', 380, 'rare'),
  g('snowglobe', 'Снежный шар', 500, 'rare'),
  g('giftbox', 'Сюрприз', 650, 'rare'),
  g('lantern', 'Фонарик', 850, 'rare'),
  g('potion', 'Зелье', 1100, 'epic'),
  g('heart', 'Сердце на ленте', 1500, 'epic'),
  g('dice', 'Кубик удачи', 2000, 'epic'),
  g('snowman', 'Снеговик', 2700, 'epic'),
  g('crystal', 'Кристалл', 3600, 'epic'),
  g('planet', 'Планета', 4800, 'epic'),
  g('key', 'Золотой ключ', 6500, 'legendary'),
  g('ring', 'Кольцо', 9000, 'legendary'),
  g('trophy', 'Кубок', 12500, 'legendary'),
  g('hare', 'Заяц Шнурок', 18000, 'legendary'),
  g('rocket', 'Комета', 26000, 'legendary'),
  g('crown', 'Корона', 40000, 'mythic'),
  g('diamond', 'Большой алмаз', 65000, 'mythic'),
  g('bow', 'Золотой бант', 100000, 'mythic'),
];
export const GIFT = Object.fromEntries(GIFTS.map((x) => [x.id, x]));

const c = (id, name, price, hue, items) => ({ id, name, price, hue, items });
// Бесплатный кейс раз в сутки: price — расчётная цена, по ней считаются шансы.
export const DAILY_CASE = c('daily', 'Кейс дня', 60, 265, ['candy', 'cookie', 'clover', 'mushroom', 'balloon', 'donut', 'bell', 'giftbox', 'heart']);
export const CASES = [
  c('sweets', 'Сладости', 30, 330, ['candy', 'cookie', 'donut', 'lollipop', 'cupcake', 'cherry']),
  c('meadow', 'Лесная поляна', 45, 140, ['candy', 'clover', 'mushroom', 'cherry', 'potion', 'dice']),
  c('winter', 'Зимняя сказка', 65, 205, ['candy', 'cookie', 'bell', 'snowglobe', 'lantern', 'snowman']),
  c('party', 'Праздник', 120, 20, ['cookie', 'balloon', 'lollipop', 'cupcake', 'giftbox', 'heart', 'trophy']),
  c('magic', 'Магия', 250, 275, ['clover', 'mushroom', 'bell', 'lantern', 'potion', 'crystal', 'planet']),
  c('love', 'Любовь', 320, 345, ['candy', 'lollipop', 'cherry', 'heart', 'ring', 'diamond']),
  c('luck', 'Удача', 500, 95, ['clover', 'bell', 'cherry', 'dice', 'key', 'trophy']),
  c('space', 'Космос', 700, 230, ['balloon', 'bell', 'lantern', 'crystal', 'planet', 'rocket']),
  c('laces', 'Шнурок', 1000, 300, ['lollipop', 'giftbox', 'heart', 'hare', 'bow']),
  c('treasure', 'Сокровища', 1500, 42, ['bell', 'potion', 'crystal', 'key', 'ring', 'trophy', 'crown', 'diamond']),
  c('royal', 'Королевский', 5000, 255, ['giftbox', 'snowman', 'planet', 'ring', 'trophy', 'crown', 'diamond', 'bow']),
];
