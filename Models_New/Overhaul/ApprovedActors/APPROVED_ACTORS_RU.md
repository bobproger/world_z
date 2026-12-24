# 10a / 10b — отдельный, необязательный адаптер ранее одобренных моделей

Не применять одновременно с альтернативной реализацией Клода. Он уже знает про single-material bug. Эти файлы — запасной проверяемый вариант и точная схема интеграции для разработчика, **не новая ветка, APK или утверждение, что V4 уже виден в игре**. Текущий Claude HEAD проверен: e5aff749ec513a4fc1701b844559ac36f51d007d; code patches написаны поверх route27, сохраняют market grip, зал, камеру и существующие правила.

## Подтверждённый разрыв

В e5aff74 `ImportRules.cs` отключает FBX material import, `CharacterBuilder` ставит в каждой модели один материал на renderer, `CharacterBody` и дальний graft используют sharedMaterial (только первый слот). Для V1 это соответствовало одному атласу. Для шести одобренных V4 ровно одна skinned mesh, но 2–3 **разных submesh/material slots**. Финальный конь требует 2 слота во всех LOD. Простая замена FBX при таком импорте покажет неправильные лицо/волосы/тело. Кроме того, прежнее ограничение 1024 для всех character textures (кроме Hero) уменьшит оригинальные 2048 лица; *_MetalSmooth не считался linear data; groom coverage не включён. Два стандартных LOD V1 не используют новые третьи уровни.

Свежий Blender 4.3.2 import 21 файлов: один skinned mesh на каждом, ни одного изменения armature path/rest pose/mesh matrix между LOD каждого персонажа. Реальные имена и треугольники **каждого** слота, точные git blob IDs, размеры и исходники описаны в `reimport_slots.json` и `approved_asset_paths.json`. Все 49 используемых файлов сверены с настоящими git blob SHA в уже существующем art branch `dot/models-v2`, 7b6105ed539694aff30648f2037dcfd0dfdbd18a. Не генерировать заново и не копировать рендеры PNG/скриншоты в Unity Assets.

## 10a — только 6 NPC V4

Источник: art branch `Models_New/People/`. По manifest скопировать **18 FBX и 16 карт** в отдельный путь `KingdomOfTheDead/Assets/Kingdom/Characters/Royals/V4/` (FBX рядом; texture files в Textures/). Не заменять существующие V1 FBX и `People_Atlas.png`: они остаются fallback. Не включать в V4 общий People_Atlas; не нужны превью и исходные JSON как runtime assets.

| Имя | LOD0 | LOD1 | LOD2 |
|---|---:|---:|---:|
| Guard_North | 16 804 | 5 146 | 1 430 |
| Guard_Gold | 16 801 | 5 154 | 1 439 |
| Trader_North | 16 802 | 5 054 | 1 337 |
| Trader_Gold | 16 668 | 5 174 | 1 461 |
| King_North | 19 101 | 5 747 | 1 439 |
| Queen_Gold | 19 101 | 5 864 | 1 565 |

Точный контракт:
- Court_North_Outfit или Court_Gold_Outfit → URP Lit. Base Map Court_*_Color.jpg sRGB; Court_*_MetalSmooth.png linear R=Metallic, A=Smoothness, multiplier=1.0. Back cull и opaque.
- {Имя}_SkinEyes → собственный sRGB JPG, opaque, metallic=0, Smoothness=.36. 2048² на всех шести.
- {Имя}_Groom → свой PNG c alpha, URP Lit opaque+Alpha Clipping, cutoff=.30, Render Face Both, smoothness=.27. Alpha coverage mipmaps. Стражи groom 256²; прочие исходные 1024². На LOD2 он есть только у King/Queen.
- Имена сравниваются **после импорта**, в реальном порядке submesh. Никакой подмены по индексу "первый материал". Неизвестный, пропавший или повторённый слот → report.Warn и полный fallback V1 для этого персонажа.
- Импорт Generic, точные исходные иерархии GameSpace/Armature, анимации из прежнего Villagers_Work и Hero. Import Standard только на opt-in path ради сохранения имён слотов, существующие импортные правила V1 не меняются. Отдельные generated materials используются в игре.
- 3 LOD на одном существующем Animator и skinned mesh renderer. Только один mesh одновременно; reference mesh/bones/bounds/sharedMaterials меняются вместе. Editor checks bind poses по имени и клип-пути. Отсутствующий/несовместимый ассет → прежний V1.
- Начальная дистанция Low 8/22 м, остальные 10/26 м, hysteresis .8 м. Это не замер FPS, а осторожная стартовая настройка. Для близкого разговора обязательно сравнить LOD0 на настоящем экране. В LOD0 SkinEyes геометрия ~5 460 tris, в LOD1 ~1 850. **Не уменьшать лица вслепую до 512 и не ставить только LOD1 вплотную**: это отдельное художественное решение после A/B рендера владельцем. В адаптере сохранены исходные 2048 лица/одежды, Android ASTC 6×6, mipmaps, без добавления normal maps. Не менять все глобальные профили качества.

## 10b — отдельно финальный конь (после 10a)

Источник art branch `Models_New/Horse/`. По manifest скопировать **3 LOD FBX + 1 rigid Tack FBX + 11 точных текстур** в `KingdomOfTheDead/Assets/Kingdom/Characters/Horse/Detail/` (FBX рядом, текстуры в Textures/). Не копировать `KD_Horse_Clips.fbx` заново: e5aff74 уже содержит точный SHA 66344e08246af3b347bf2829dfafa03ebac23c10. Сохраняются старые 13+10 клипов, исходный хомут, правила перемещения/физика/повод. Не копировать preview, optional skinned tack (runtime использует rigid отдельные части), сырые Horse_Roughness.png / Horse_Groom_Roughness.png: упакованные smoothness уже есть. Не удалять старые ассеты, нужна fallback модель.

- Реальные LOD 13 552 / 5 006 / 1 649 tris, всегда одна skinned mesh, два slots:
  - KD_FieldHorse_Coat = BaseMap одной из 5 мастей (Bay, Black, Grey, Palomino, Pinto), Horse_Normal (normal map), Horse_MetallicSmoothness (linear, alpha=smoothness), URP Lit opaque.
  - KD_FieldHorse_Groom = Horse_Mane, у Palomino Horse_Mane_Palomino, Horse_Groom_MetallicSmoothness linear, alpha clip .26, обе стороны. Alpha coverage mipmaps. Не переназначать body coat на groom.
- Стандартный HorseCoats путь V1 по-прежнему работает, новые масти переключают оба слота через общий SteedActor.Coat, включая торговые караваны (Black/Palomino). Это удаляет ошибку Wagon, ранее заменявшего лишь первый sharedMaterial. В detail режиме GameContent больше не удерживает старый массив HorseCoats из пяти прежних цветов; если арт отсутствует, V1 массив остаётся.
- Седло и отдельные детали нового rigid Tack с Horse_Tack_Leather; реально проверены все 9 узлов Straps, 4 rigid mesh / 836 tris, старый RiderSocket, 51 кость. Проверка откажется от detail при отсутствии требуемой сбруи. Не заменять родительские узлы клипов и не масштабировать отдельно FBX. Внешний Visual parent=.975, вне Animator; существующий игровой SteedMotion.Size остается 1.1. RiderSocket canonical z-up 1.2849995 м, после .975 — 1.2528745 м (до существующего игрового scale). Масштаб применяется ровно один раз вместе с седлом и точками; позиция всадника через прежний RiderSocket, без нового arbitrary offset. Проверить живую посадку, старые анимации и сбрую/телеги.
- Начальные дистанции Low 9/26 м, остальные 16/38 м, mounted pin LOD0. Ближние 2K карты не уменьшены; на слабом Android можно сравнить LOD1/1024 как эксперимент с настоящей сценой, без преждевременного ухудшения. Фактический FPS не известен.

## Размеры и ограничения Android

Метаданные Git tree e5aff74: в Characters всего 104 888 151 байт (69 FBX 78 715 052; 29 PNG/JPG 25 991 109; meta 181 990). Это **сумма исходников**, не размер APK, не одновременно выделенная RAM. Старые Horse_BaseColor, Normal, MetallicSmoothness и RidingHorse.fbx не назначены явно в актуальном CharacterBuilder/MaterialKit, но без Unity dependency graph/BuildReport нельзя обещать их исключение. Их не удаляем.

- Новые V4 NPC используемые исходники: 18 FBX 8 934 808 B + 16 textures 13 761 947 B = 22 696 755 B.
- Новый Horse body/tack: 4 FBX 1 298 848 B + 11 textures 31 432 994 B = 32 731 842 B; прежние анимации не дублируются.
- Суммарная **идеальная оценка** ASTC блоков с полными mip chain для всех уникальных карт одновременно: V4 26.29 MiB (6×6), Horse 19.66 MiB (6×6 цвет/маски, 5×5 normal). Не измеренная Unity runtime RAM: CPU копии, fallback устройства, material imports, GPU allocations, shared assets и загрузка влияют на реальные цифры. Не оценка ZIP/APK.
- Нельзя гарантировать общий бюджет 250 000 видимых tris: даже один LOD0 V4 ≈16.7–19.1k, конь ≈13.6k. В Townsfolk Low максимум 9 жителей, Medium 13, High 18; если все новые LOD0 оказались бы одновременно близко, верхняя грубая граница только для них ≤172k/248k/344k. Фактические LOD, расстановка, кадр, тени, фрустум и обычные V1 жители сокращают/меняют это. Экранный лимит и 30 FPS измерять на устройстве. Git 100 MB — ограничение одного файла, не этого суммарного списка файлов.

## Проверено / не проверено

- 21 свежих повторных FBX import, 18 NPC + 3 коня, точные слоты и bind pose (Blender 4.3.2). 49 локальных исходников побайтно подтверждены blob SHA опубликованной art branch. RiderSocket и 9 anchors/4 meshes отдельно.
- C# Runtime + Editor typecheck обе ступени после route27: 0 ошибок, 0 предупреждений, локальные 2021.3.33 UnityEngine + 2021.1 Editor reference DLL / URP проверочные типы. Не запуск Unity 6000.3.
- В NUnit 10a 8/8, 10b 9/9 — exact slot name/order и duplicate rejection, путь импортных настроек, профильные границы с hysteresis/телепортацией, 5 мастей. 10a → 10b чистое применение и сравнение всех итоговых файлов. Нет Unity runtime, HLSL, APK, actual FPS, actual texture memory.
- Для настоящей Unity editor сборки добавлены опциональные ProjectCheck-проверки: принудительно 0→1→2→0, число skinned renderers, Animator, конкретные Mesh и sharedMaterials, поиск ошибок shader. Они только написаны и typechecked, ещё НЕ выполнены в Unity.
- Импорт Name-based materials штатный API, но конкретные имена и зависимости Unity должны подтвердиться импортным логом. Если он называет slots иначе, нет ожидаемой кости/пути клипа или bind pose отличается, адаптер оставляет прежний визуал; проверять отсутствие fallback warning. Это важнее неработающего нового персонажа.

## Порядок

1. Если нужны именно эти адаптеры, применить 10a после route27. 10a работает самостоятельно; 10b только после 10a. Без новых папок всё остаётся V1. Источник не копировать повторно, если Клод уже реализовал собственную схему.
2. Скопировать только manifest assets из art branch, с точными именами и пути; импорт, Kingdom → Собрать проект. Убедиться, что V4 выбран для всех шести и Horse Detail выбран, нет fallback.
3. Один и тот же дневной/сумеречный свет, одинаковая камера: близко лицо/глаза/губы/пряди, затем 10/25/50 м и обратный переход; Talk, Carry, Walk. Проверить clipping волос и нормальную кожу.
4. Конь: все 5 мастей, LOD0/1/2, круп, копыта, грива, седло, посадка, RiderSocket, шаг/рысь/галоп, телега и две караванные масти. 
5. Frame Debugger, Memory Profiler/Build Report: actual materials/submeshes, ASTC и peak memory; не принимать 512 лицо до реального сравнения. Проверить 30 FPS/250k на слабом Android с новым городом.
6. Откат: удалить/переместить только opt-in папки за пределы Assets и пересобрать GameContent или обратное применение патчей в порядке 10b→10a. Старые ассеты/анимации нетронуты.

Unity API (официально):
- https://docs.unity3d.com/6000.0/Documentation/ScriptReference/ModelImporterMaterialImportMode.ImportStandard.html
- https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Renderer-sharedMaterials.html
- https://docs.unity3d.com/6000.0/Documentation/ScriptReference/SkinnedMeshRenderer-sharedMesh.html
- https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Mesh-bindposes.html
- https://docs.unity3d.com/6000.0/Documentation/ScriptReference/TextureImporter-mipMapsPreserveCoverage.html
