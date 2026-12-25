# Источники и лицензии
- Пользовательские модели и изготовленные для игры карты/ассеты предназначены для KINGDOM OF THE DEAD.
- Готовые анимации зомби и героя: Quaternius Universal Animation Library / KinemIQ Free Animation Pack, CC0 1.0, https://quaternius.com/packs/universalanimationlibrary2.html и https://kinemiq.app/free-game-animations/. Ретаргет на исходные модели, оригинальные имена в манифестах.
- 100STYLE героя: The 100STYLE Dataset - Ian Mason (Mason, Starke, Komura 2022), CC BY 4.0 https://creativecommons.org/licenses/by/4.0/ и https://www.ianxmason.com/100style/. Указать в credits. Доп. документы ACCAD/Quaternius внутри Hero.
- Конь: Quaternius Ultimate Animated Animals, CC0 https://quaternius.com/packs/ultimateanimatedanimals.html. Пользовательская геометрия и текстуры.
- Дракон: пользовательская геометрия, движения AFK.ai Dragon, CC0 https://afk.ai/auto-rig/dragon. Ретаргет, исправленная спина и пасть, FX атлас подготовлены для игры.
- Сохранять вложенные README, QA и license-файлы. Не заявлять реальную Android производительность без измерений.

- Optional_Actor_Run для Fast Zombie: The 100STYLE Dataset - Ian Mason, CC BY 4.0, реальная запись Zombie_FR, отрезок и ретаргет. Обязательна атрибуция, как для 100STYLE героя.

- Зомби V2: ходьба/бег на основе реальных записей The 100STYLE Dataset - Ian Mason, CC BY 4.0, https://www.ianxmason.com/100style/ ; часть движений Quaternius/KinemIQ CC0. Указать эти источники в credits. Точная запись для каждого клипа в README и манифесте.
- Медведь: Grab3D «Grizzly Bear», CC0 1.0, https://grab3d.com/models/animals/grizzly-bear/ ; переработка для игры — GPT (Models_New/Nature, ветка dot/models-v2).
- Земля, кора и хвоя: Poly Haven, CC0 1.0, https://polyhaven.com/ (leafy_grass, forest_ground_04, river_small_rocks, rock_ground_02, damp_beach_sand, pine_bark, pine_sapling_medium). Кроны шести пород собирает Tools/assets/build_living_trees.py.
- Люди королевств V4 (король, королева, стража, горожане): основа лиц, рук, глаз и причёсок — MakeHuman Community, CC0 1.0, https://static.makehumancommunity.org/about/license.html ; одежда, броня и подгонка — GPT для этой игры (Models_New/People, ветка dot/models-v2).
- Конь V6: геометрия и шерсть Grab3D, CC0 1.0, https://grab3d.com/ (создан с помощью ИИ, это указано автором); сбруя и подгонка — GPT (Models_New/Horse). Скелет и движения прежние.
- Мостовая, луг, папоротник, кусты и валуны: нарисованы и построены скриптами проекта (`Tools/assets/build_paving.py`, `build_meadow.py`, `build_undergrowth.py`), чужих файлов нет.
- Олень: «Walk Deer», автор Eseyeyo, CC BY 4.0, https://sketchfab.com/3d-models/7d988ce63dae499297bc2c46007240f0 ; выпрямлен, перекрашен, новый скелет, шаг — его собственный (`Tools/assets/build_beasts.py`).
- Кабан: «Pig», автор bokadigimon, CC BY 4.0, https://sketchfab.com/3d-models/6d78fe9cec03483ba6d3e4ff30dc6265 ; форма, шерсть, щетина, клыки и скелет переделаны (`Tools/assets/build_beasts.py`).
- Ходы коня, бег оленя и кабана: «Horse Walk» (93b53ddcec414592842753d1819f3133), «Horse Trot» (7e24b8c46d284b519d416035e6445903), «Horse Run Cycle On Place» (8451f03cb1564436bfaa3964dd619a86), автор creatureanimator, CC BY 4.0, https://sketchfab.com/creatureanimator ; точки суставов в `Tools/assets/motion/horse_gaits.json`, перенос — `build_horse_gaits.py`.
- Лук и арбалет: «Medieval Bow (Game Model)» (4909c74fb03645ac99ca11ddfd036c2a), «Medieval Crossbow (Game Model)» (697aa7fee7894ad2aa0e87ebc1b9d631), автор makivic, CC BY 4.0, https://sketchfab.com/makivic ; перекраска и сборка — `Tools/assets/build_archery.py`. Стрела и болт — свои.
