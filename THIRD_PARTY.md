# Сторонние компоненты и лицензии

## Что попадает в игру

| Компонент | Версия | Лицензия | Роль |
|---|---|---|---|
| Flax Engine | 1.13.2, сборка 7015, коммит `f0ff36d6` | [Flax Engine EULA](https://flaxengine.com/licensing/), файл `LICENSE.md` в исходниках | движок |
| .NET runtime (Mono для Android, CoreCLR для Linux) | 10.0.x | MIT | выполнение C# |
| NVIDIA PhysX (форк Flax) | 5.1.3 | BSD-3-Clause | физика и `WheeledVehicle` |
| NvCloth (форк Flax) | исходники Flax | NVIDIA, условия в `Source/ThirdParty/NvCloth/License.txt` | входит в движок, игрой не используется |
| OpenAL Soft | 1.24.3 | LGPL-2.0-or-later | вывод звука |
| Ogg, Vorbis | коммиты в `build_deps_android.sh` | BSD-3-Clause | чтение звука |
| FreeType | 2.13.2 | FTL | шрифты |
| msdfgen | 1.13 | MIT | шрифты |
| Newtonsoft.Json (форк Flax) | ветка `flax-net100` | MIT | настройки движка |
| Vulkan Memory Allocator, meshoptimizer, LZ4, fmt, pugixml, rapidjson, stb, Tracy, Recast | в исходниках Flax | MIT, BSD, zlib | части движка |
| SMAA, таблицы сглаживания | репозиторий iryoku/smaa | MIT | таблицы высокого уровня сглаживания |
| Шрифты Play, Manrope | файлы в `ArtSource/fonts` | OFL-1.1 | интерфейс, знаки |
| Шрифты Roboto, Inconsolata | пакеты Ubuntu | Apache-2.0, OFL-1.1 | служебные шрифты движка |
| Фотоматериалы ambientCG | список в `Docs/ASSETS.md` | CC0-1.0 | исходники текстур |

Полные тексты лицензий сторонних библиотек движка лежат в `Source/ThirdParty/*` его исходников.

**Важно для публикации.** OpenAL Soft распространяется по LGPL и на Android вкомпонован статически, как это делает сам Flax. Перед публикацией в магазине проверьте выполнение условий LGPL и Flax EULA с юристом: это техническая справка, а не юридическое заключение.

## Инструменты сборки, в игру не попадают

.NET SDK 10.0.116, clang 18, CMake, Ninja, JDK 21, Android SDK и NDK r27+, Gradle 8.3 (обёртка из шаблона Flax), Python 3 с пакетами из `Tools/requirements.txt`, xUnit 2.9.3.

## Что создано для проекта

Модели, звук, значки, вывески, знаки, номера и код созданы для этого проекта. Марки и названия на машинах и вывесках вымышлены.
