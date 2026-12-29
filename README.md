# Квартал после дождя

Прогулка от первого лица по небольшому жилому кварталу. Один законченный отрезок мира: шесть панельных пятиэтажек, двор с деревьями, проезд, улица, гаражи, лужи, машины у подъездов. Работает в браузере и как приложение для Android, сеть во время игры не нужна.

| Документ | О чём |
|---|---|
| [`docs/REPORT_V3.md`](docs/REPORT_V3.md) | версия 3.0: что переделано, измерения, недостатки |
| [`docs/PERFORMANCE.md`](docs/PERFORMANCE.md) | объём работы для GPU, память, размеры, результаты проверок |
| [`docs/CHANGES_V2.md`](docs/CHANGES_V2.md) | что исправлено во второй версии |
| [`docs/REPORT_FOR_GPT.md`](docs/REPORT_FOR_GPT.md) | полный технический отчёт для ИИ-ассистента: устройство, цифры, проблемы, вопросы |
| [`docs/LIMITS.md`](docs/LIMITS.md) | что не проверено и где картинка уступает фотографии |
| [`ASSETS.md`](ASSETS.md) | все сторонние материалы, авторы и лицензии |
| [`docs/screenshots`](docs/screenshots) | снимки из работающей игры |
| [`docs/compare`](docs/compare) | те же ракурсы до и после переработки графики |
| [`AGENTS.md`](AGENTS.md) | постоянные требования для тех, кто меняет проект |

## Запуск в браузере

Нужен Node.js 22 или новее.

```
npm ci
npm run build
npm run preview      # http://127.0.0.1:4173
```

Для разработки — `npm run dev`. Открыть `dist/index.html` двойным щелчком нельзя: браузер не отдаёт модули и WebAssembly с `file://`, нужен любой локальный веб-сервер.

Профиль графики выбирается сам и меняется в меню. Чтобы задать его при запуске, добавьте к адресу `?profile=low`, `medium`, `high` или `ultra`.

## Управление

| | Телефон | Компьютер |
|---|---|---|
| Идти | палец на левой половине экрана | `W A S D` или стрелки |
| Осмотреться | палец на правой половине | мышь: щелчок захватывает курсор |
| Медленно / быстро | отклонить палец слабее / сильнее | `Ctrl` или `C` / `Shift` |
| Меню | кнопка в углу | `Esc` |

## Сборка APK

Нужны JDK 21 и Android SDK (platform 36, build-tools 36). Путь к SDK берётся из `ANDROID_HOME`.

```
npm ci
tools/build-android.sh debug       # build/quarter-debug.apk
```

Скрипт собирает веб-часть, кладёт её в пакет, запускает Gradle и проверяет готовый файл: имя пакета, выравнивание, подпись. Установка на подключённый телефон: `adb install build/quarter-debug.apk`; можно и просто скопировать файл на телефон и открыть его.

APK подписан отладочным ключом. Для магазина нужна сборка `tools/build-android.sh release` и ваш собственный ключ подписи: в проекте его нет.

Требования к телефону: Android 7 и новее, WebView с WebGL 2, поддержка ASTC, свободные 1,5 ГБ.

## Пересборка мира

Для игры и APK этого не нужно: готовые ассеты лежат в `public/assets`. Пересборка нужна, если меняется сам квартал.

```
pip install -r requirements.txt          # Python 3.13
python3 -m venv /opt/bpy-venv && /opt/bpy-venv/bin/pip install bpy   # Blender как модуль; другой путь — через BPY=…
tools/fetch-sources.sh                   # исходные сканы, модели и записи, несколько гигабайт
python3 tools/textures/pack.py .cache/ms .cache/world/raw .cache/tex
Q=1.0 tools/build-world.sh bake          # геометрия, свет, текстуры
# дальше tools/bake превращает сцену в готовые страницы v3: порядок шагов — в AGENTS.md
npm run build && node tools/world/exposure.mjs   # карта автоэкспозиции: её измеряет сама игра
python3 tools/audio.py .cache/fsd public/assets/audio .cache/world/world.json
python3 tools/registry.py                # обновить реестр лицензий
```

## Проверки

```
npm run typecheck
npm run test:walk
npm run test:system
npm run test:endurance
npm run shots
node tools/test/counters.mjs low medium high
```

Тестам нужен Playwright с Chromium. Что именно они проверяют, описано в `docs/PERFORMANCE.md`.
