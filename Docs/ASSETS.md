# Реестр ассетов

Создан командой `python3 Tools/art/asset_register.py` по манифесту импорта. Размеры и треугольники прочитаны из файлов, а не вписаны руками. Импорт считается проверенным, если файл игры собран: импортёр (`Source/GameEditor/AssetImporter.cs`) сверяет габариты модели с манифестом с точностью 1 % и останавливает сборку при расхождении.

Все модели, звуки и текстуры без отметки ambientCG созданы для этого проекта скриптами из репозитория; права принадлежат владельцу проекта. Готовые чужие модели и записи звука не использованы.

## Модели

| Ассет | Скрипт | Габариты Ш×В×Д, см | Треугольники по LOD | Импорт |
|---|---|---|---|---|
| Test/ControlCube | test_assets.py | 100 × 100 × 100 | 108 | проверен |
| Test/StudioBall | test_assets.py | 100 × 100 × 100 | 9 168 | проверен |
| Test/StudioPlate | test_assets.py | 100 × 100 × 3 | 108 | проверен |
| Game/Street/street_detail0 | street.py | 1869 × 293.3 × 13252 | 144 | проверен |
| Game/Street/street_detail1 | street.py | 1970 × 778.5 × 13252 | 1 044 | проверен |
| Game/Street/street_detail2 | street.py | 3140 × 912.5 × 13252 | 1 854 | проверен |
| Game/Street/street_detail3 | street.py | 1871 × 371.3 × 13252 | 164 | проверен |
| Game/Street/street_skyline | street.py | 142250 × 31481.1 × 20005 | 262 | проверен |
| Game/Street/street_road0 | street.py | 1830 × 0 × 15000 | 48 | проверен |
| Game/Street/street_road1 | street.py | 1830 × 0 × 15000 | 48 | проверен |
| Game/Street/street_road2 | street.py | 1830 × 0 × 15000 | 48 | проверен |
| Game/Street/street_guard | street.py | 18.1 × 78 × 15000 | 1 726 / 392 | проверен |
| Game/Street/street_wall | street.py | 57 × 81 × 15000 | 264 / 14 | проверен |
| Game/Street/street_side | street.py | 25960 × 15.5 × 15000 | 62 | проверен |
| Cooking/hull_hero | hulls.py | 184.28 × 117.01 × 446.14 | 72 | проверен |
| Cooking/hull_hatch | hulls.py | 176.96 × 127.95 × 404.14 | 76 | проверен |
| Cooking/hull_sedan | hulls.py | 180.72 × 122.1 × 459.71 | 72 | проверен |
| Cooking/hull_cross | hulls.py | 185.66 × 135.9 × 441.32 | 76 | проверен |
| Cooking/hull_van | hulls.py | 201.44 × 198.27 × 555.03 | 70 | проверен |
| Game/Cars/car_contact | props.py | 100 × 0 × 100 | 2 | проверен |
| Game/Effects/fx_quad | props.py | 100 × 100 × 0 | 2 | проверен |
| Game/City/city_new0 | city.py | 11248.2 × 6690 × 15000 | 14 062 / 5 698 / 1 026 | проверен |
| Game/City/city_new1 | city.py | 11001.3 × 6370 × 15000 | 14 552 / 6 230 / 944 | проверен |
| Game/City/city_new2 | city.py | 10588.9 × 6270 × 15000 | 15 666 / 5 838 / 928 | проверен |
| Game/City/city_new3 | city.py | 10580.8 × 7280 × 15000 | 10 884 / 5 248 / 1 086 | проверен |
| Game/City/city_old0 | city.py | 11373.5 × 3120 × 15000 | 12 026 / 2 634 / 748 | проверен |
| Game/City/city_old1 | city.py | 10682.5 × 3120 × 15000 | 11 082 / 3 026 / 748 | проверен |
| Game/City/city_old2 | city.py | 10791.5 × 3440 × 15000 | 11 226 / 2 884 / 746 | проверен |
| Game/City/city_old3 | city.py | 11226 × 3440 × 15000 | 12 498 / 2 572 / 794 | проверен |
| Game/City/city_biz0 | city.py | 10700.8 × 9520 × 15000 | 15 052 / 10 056 / 1 310 | проверен |
| Game/City/city_biz1 | city.py | 10834 × 8510 × 15000 | 14 606 / 8 942 / 1 362 | проверен |
| Game/City/city_biz2 | city.py | 10694.4 × 9520 × 15000 | 18 414 / 8 648 / 1 396 | проверен |
| Game/City/city_biz3 | city.py | 11289.3 × 8560 × 15000 | 15 770 / 7 968 / 1 536 | проверен |
| Game/City/city_park0 | city.py, trees.py | 8085.46 × 5310 × 14800 | 2 958 | проверен |
| Game/City/city_park1 | city.py, trees.py | 7233.5 × 7230 × 14800 | 3 076 | проверен |
| Game/Cars/hero_body | build_cars.py, cars.py, car_build.py | 202.69 × 126.62 × 450.8 | 40 342 / 17 836 | проверен |
| Game/Cars/hero_cabin | cabin.py | 197.68 × 118.62 × 286.03 | 37 888 / 12 660 | проверен |
| Game/Cars/hero_wheel | wheel.py | 23.5 × 63.92 × 63.92 | 6 092 / 1 455 / 396 | проверен |
| Game/Cars/hero_caliper | wheel.py | 6 × 8.17 × 17.5 | 144 | проверен |
| Game/Cars/hero_steering | cabin.py | 39.5 × 37.25 × 6.35 | 3 020 | проверен |
| Game/Cars/hero_needle | cabin.py | 1.7 × 6 × 0.55 | 82 | проверен |
| Game/Cars/parked_hatch | build_cars.py, cars.py | 197.29 × 149.45 × 404.13 | 6 798 / 1 696 / 550 | проверен |
| Game/Cars/car_hatch | build_cars.py, cars.py, car_build.py | 197.29 × 133.23 × 406.41 | 18 754 / 5 812 / 996 / 550 | проверен |
| Game/Cars/wheel_hatch | wheel.py | 21.5 × 61 × 61 | 1 450 / 396 | проверен |
| Game/Cars/parked_sedan | build_cars.py, cars.py | 202.05 × 146.6 × 463.2 | 6 808 / 1 695 / 417 | проверен |
| Game/Cars/car_sedan | build_cars.py, cars.py, car_build.py | 202.05 × 130.4 × 465.64 | 18 868 / 6 118 / 995 / 417 | проверен |
| Game/Cars/wheel_sedan | wheel.py | 21.5 × 63 × 63 | 1 332 / 396 | проверен |
| Game/Cars/parked_cross | build_cars.py, cars.py | 203.21 × 167.9 × 442.02 | 7 652 / 1 694 / 517 | проверен |
| Game/Cars/car_cross | build_cars.py, cars.py, car_build.py | 203.21 × 145.57 × 443.97 | 16 364 / 6 068 / 997 / 517 | проверен |
| Game/Cars/wheel_cross | wheel.py | 21.5 × 71 × 71 | 1 450 / 396 | проверен |
| Game/Cars/parked_van | build_cars.py, cars.py | 211.24 × 238.27 × 557.31 | 6 572 / 1 651 / 416 | проверен |
| Game/Cars/car_van | build_cars.py, cars.py, car_build.py | 211.24 × 214.39 × 557.4 | 17 170 / 5 170 / 994 / 416 | проверен |
| Game/Cars/wheel_van | wheel.py | 21.5 × 68 × 68 | 1 332 / 396 | проверен |
| Game/Street/street_dress0 | street.py, trees.py | 882.96 × 1056.41 × 7224.96 | 9 756 / 2 528 / 762 | проверен |
| Game/Street/street_dress1 | street.py, trees.py | 826.56 × 1110.89 × 7148.57 | 7 628 / 1 992 / 714 | проверен |
| Game/Street/street_dress2 | street.py, trees.py | 1254.3 × 1023.3 × 7348.98 | 9 732 / 2 936 / 962 | проверен |
| Game/Street/street_dress3 | street.py, trees.py | 806.83 × 1221.07 × 7160.61 | 9 756 / 2 456 / 798 | проверен |
| Game/Street/street_dress4 | street.py, trees.py | 1164.76 × 1071.48 × 7192.59 | 7 584 / 2 092 / 558 | проверен |
| Game/Street/street_dress5 | street.py, trees.py | 1200.42 × 1207.49 × 7320.26 | 9 288 / 2 612 / 770 | проверен |

## Текстуры

| Ассет | Скрипт | Происхождение | Размер | Назначение | Импорт |
|---|---|---|---|---|---|
| Game/Textures/Noise | textures.py | своя графика | 512×512 | данные, linear | проверен |
| Game/Textures/Tyre_Normal | textures.py | своя графика | 512×512 | нормали, linear | проверен |
| Game/Textures/Tyre_Mask | textures.py | своя графика | 512×512 | маска, linear | проверен |
| Game/Textures/Plates | textures.py | своя графика | 1024×1024 | цвет, sRGB | проверен |
| Game/Textures/Cluster | textures.py | своя графика | 1024×512 | цвет, sRGB | проверен |
| Game/Textures/Screen | textures.py | своя графика | 512×256 | цвет, sRGB | проверен |
| Game/Textures/Sky | environment.py, clouds.py | своя, процедурная | 4096×1024 | цвет, sRGB | проверен |
| Game/Textures/Leather_NormalDX | textures.py | фото ambientCG (CC0-1.0) + обработка | 512×512 | нормали, linear | проверен |
| Game/Textures/Asphalt | street_textures.py | фото ambientCG (CC0-1.0) + обработка | 1024×1024 | цвет, sRGB | проверен |
| Game/Textures/Asphalt_Normal | street_textures.py | фото ambientCG (CC0-1.0) + обработка | 1024×1024 | нормали, linear | проверен |
| Game/Textures/Grass | street_textures.py | фото ambientCG (CC0-1.0) + обработка | 1024×1024 | цвет, sRGB | проверен |
| Game/Textures/Grass_Normal | street_textures.py | фото ambientCG (CC0-1.0) + обработка | 1024×1024 | нормали, linear | проверен |
| Game/Textures/Paving | street_textures.py | фото ambientCG (CC0-1.0) + обработка | 1024×1024 | цвет, sRGB | проверен |
| Game/Textures/Paving_Normal | street_textures.py | фото ambientCG (CC0-1.0) + обработка | 1024×1024 | нормали, linear | проверен |
| Game/Textures/Concrete | street_textures.py | фото ambientCG (CC0-1.0) + обработка | 1024×1024 | цвет, sRGB | проверен |
| Game/Textures/Concrete_Normal | street_textures.py | фото ambientCG (CC0-1.0) + обработка | 1024×1024 | нормали, linear | проверен |
| Game/Textures/RoadMask0 | street_textures.py | фото ambientCG (CC0-1.0) + обработка; разметка своя | 1024×4096 | данные, linear | проверен |
| Game/Textures/RoadMask1 | street_textures.py | фото ambientCG (CC0-1.0) + обработка; разметка своя | 1024×4096 | данные, linear | проверен |
| Game/Textures/RoadMask2 | street_textures.py | фото ambientCG (CC0-1.0) + обработка; разметка своя | 1024×4096 | данные, linear | проверен |
| Game/Textures/Facade_new_c | facades.py, facade_canvas.py | фото ambientCG (CC0-1.0) + обработка; геометрия фасада своя | 2048×2048 | цвет, sRGB | проверен |
| Game/Textures/Facade_new_n | facades.py, facade_canvas.py | фото ambientCG (CC0-1.0) + обработка; геометрия фасада своя | 2048×2048 | нормали, linear | проверен |
| Game/Textures/Facade_new_m | facades.py, facade_canvas.py | фото ambientCG (CC0-1.0) + обработка; геометрия фасада своя | 2048×2048 | данные, linear | проверен |
| Game/Textures/Facade_old_c | facades.py, facade_canvas.py | фото ambientCG (CC0-1.0) + обработка; геометрия фасада своя | 2048×2048 | цвет, sRGB | проверен |
| Game/Textures/Facade_old_n | facades.py, facade_canvas.py | фото ambientCG (CC0-1.0) + обработка; геометрия фасада своя | 2048×2048 | нормали, linear | проверен |
| Game/Textures/Facade_old_m | facades.py, facade_canvas.py | фото ambientCG (CC0-1.0) + обработка; геометрия фасада своя | 2048×2048 | данные, linear | проверен |
| Game/Textures/Facade_biz_c | facades.py, facade_canvas.py | фото ambientCG (CC0-1.0) + обработка; геометрия фасада своя | 2048×2048 | цвет, sRGB | проверен |
| Game/Textures/Facade_biz_n | facades.py, facade_canvas.py | фото ambientCG (CC0-1.0) + обработка; геометрия фасада своя | 2048×2048 | нормали, linear | проверен |
| Game/Textures/Facade_biz_m | facades.py, facade_canvas.py | фото ambientCG (CC0-1.0) + обработка; геометрия фасада своя | 2048×2048 | данные, linear | проверен |
| Game/Textures/Signs | street_textures.py | своя графика | 2048×1024 | цвет, sRGB | проверен |
| Game/UI/round | ui_art.py | своя графика | 128×128 | интерфейс | проверен |
| Game/UI/frame | ui_art.py | своя графика | 128×128 | интерфейс | проверен |
| Game/UI/shadow | ui_art.py | своя графика | 128×128 | интерфейс | проверен |
| Game/UI/disc | ui_art.py | своя графика | 128×128 | интерфейс | проверен |
| Game/UI/ring | ui_art.py | своя графика | 128×128 | интерфейс | проверен |
| Game/UI/pause | ui_art.py | своя графика | 128×128 | интерфейс | проверен |
| Game/UI/play | ui_art.py | своя графика | 128×128 | интерфейс | проверен |
| Game/UI/left | ui_art.py | своя графика | 128×128 | интерфейс | проверен |
| Game/UI/right | ui_art.py | своя графика | 128×128 | интерфейс | проверен |
| Game/UI/camera | ui_art.py | своя графика | 128×128 | интерфейс | проверен |
| Game/UI/wheel | ui_art.py | своя графика | 128×128 | интерфейс | проверен |
| Game/UI/gas | ui_art.py | своя графика | 128×128 | интерфейс | проверен |
| Game/UI/brake | ui_art.py | своя графика | 128×128 | интерфейс | проверен |
| Game/UI/gear | ui_art.py | своя графика | 128×128 | интерфейс | проверен |
| Game/UI/again | ui_art.py | своя графика | 128×128 | интерфейс | проверен |
| Game/UI/home | ui_art.py | своя графика | 128×128 | интерфейс | проверен |
| Game/UI/car | ui_art.py | своя графика | 128×128 | интерфейс | проверен |
| Game/UI/checker | ui_art.py | своя графика | 256×128 | интерфейс | проверен |
| Game/UI/fade | ui_art.py | своя графика | 8×256 | интерфейс | проверен |
| Game/Textures/Foliage | street_textures.py | фото ambientCG (CC0-1.0) + обработка | 2048×1536 | цвет с альфой, sRGB | проверен |
| Game/UI/AppIcon | icon.py | своя графика | 512×512 | интерфейс | проверен |

Наборы ambientCG (лицензия CC0-1.0, указание автора не требуется): [Asphalt025B](https://ambientcg.com/a/Asphalt025B), [Asphalt028A](https://ambientcg.com/a/Asphalt028A), [Asphalt031](https://ambientcg.com/a/Asphalt031), [Bark001](https://ambientcg.com/a/Bark001), [Bark009](https://ambientcg.com/a/Bark009), [Bricks059](https://ambientcg.com/a/Bricks059), [Bricks082A](https://ambientcg.com/a/Bricks082A), [Bricks093](https://ambientcg.com/a/Bricks093), [Concrete034](https://ambientcg.com/a/Concrete034), [Concrete037](https://ambientcg.com/a/Concrete037), [CorrugatedSteel005](https://ambientcg.com/a/CorrugatedSteel005), [Granite002A](https://ambientcg.com/a/Granite002A), [Granite002B](https://ambientcg.com/a/Granite002B), [Granite003A](https://ambientcg.com/a/Granite003A), [Grass001](https://ambientcg.com/a/Grass001), [Grass004](https://ambientcg.com/a/Grass004), [LeafSet001](https://ambientcg.com/a/LeafSet001), [LeafSet002](https://ambientcg.com/a/LeafSet002), [LeafSet004](https://ambientcg.com/a/LeafSet004), [LeafSet010](https://ambientcg.com/a/LeafSet010), [Leather026](https://ambientcg.com/a/Leather026), [ManholeCover001](https://ambientcg.com/a/ManholeCover001), [ManholeCover003](https://ambientcg.com/a/ManholeCover003), [ManholeCover005](https://ambientcg.com/a/ManholeCover005), [PavingStones037](https://ambientcg.com/a/PavingStones037), [Plaster001](https://ambientcg.com/a/Plaster001), [Plaster002](https://ambientcg.com/a/Plaster002).

## Звуки

Все звуки синтезированы скриптом `ArtSource/audio/synth.py`. Записи не использованы.

| Ассет | Вид | Длина, с | Частота, Гц | Пик, дБ | Импорт |
|---|---|---|---|---|---|
| Game/Audio/engine_on0 | цикл | 2.67 | 44100 | -3.1 | проверен |
| Game/Audio/engine_off0 | цикл | 2.67 | 44100 | -4.1 | проверен |
| Game/Audio/engine_on1 | цикл | 2.61 | 44100 | -3.1 | проверен |
| Game/Audio/engine_off1 | цикл | 2.61 | 44100 | -4.6 | проверен |
| Game/Audio/engine_on2 | цикл | 2.58 | 44100 | -4.0 | проверен |
| Game/Audio/engine_off2 | цикл | 2.58 | 44100 | -5.3 | проверен |
| Game/Audio/engine_on3 | цикл | 2.58 | 44100 | -3.3 | проверен |
| Game/Audio/engine_off3 | цикл | 2.58 | 44100 | -5.7 | проверен |
| Game/Audio/engine_on4 | цикл | 2.61 | 44100 | -3.5 | проверен |
| Game/Audio/engine_off4 | цикл | 2.61 | 44100 | -6.3 | проверен |
| Game/Audio/engine_on5 | цикл | 2.60 | 44100 | -3.6 | проверен |
| Game/Audio/engine_off5 | цикл | 2.60 | 44100 | -6.4 | проверен |
| Game/Audio/tyre_roll | цикл | 4.30 | 44100 | -4.4 | проверен |
| Game/Audio/tyre_rumble | цикл | 3.70 | 44100 | -4.0 | проверен |
| Game/Audio/tyre_squeal | цикл | 2.90 | 44100 | -5.1 | проверен |
| Game/Audio/wind | цикл | 5.90 | 44100 | -4.6 | проверен |
| Game/Audio/city | цикл | 9.70 | 44100 | -6.6 | проверен |
| Game/Audio/traffic_a | цикл | 3.41 | 44100 | -4.8 | проверен |
| Game/Audio/traffic_b | цикл | 3.39 | 44100 | -5.0 | проверен |
| Game/Audio/scrape_steel | цикл | 2.70 | 44100 | -3.0 | проверен |
| Game/Audio/scrape_concrete | цикл | 2.70 | 44100 | -3.0 | проверен |
| Game/Audio/hit_light0 | разовый | 0.89 | 44100 | -2.0 | проверен |
| Game/Audio/hit_light1 | разовый | 1.02 | 44100 | -2.0 | проверен |
| Game/Audio/hit_medium0 | разовый | 1.36 | 44100 | -2.0 | проверен |
| Game/Audio/hit_medium1 | разовый | 1.47 | 44100 | -2.0 | проверен |
| Game/Audio/hit_heavy0 | разовый | 1.90 | 44100 | -2.0 | проверен |
| Game/Audio/hit_heavy1 | разовый | 1.83 | 44100 | -2.0 | проверен |
| Game/Audio/hit_concrete0 | разовый | 1.16 | 44100 | -2.0 | проверен |
| Game/Audio/hit_concrete1 | разовый | 1.29 | 44100 | -2.0 | проверен |
| Game/Audio/shift | разовый | 0.24 | 44100 | -2.0 | проверен |
| Game/Audio/lift | разовый | 0.42 | 44100 | -2.2 | проверен |
| Game/Audio/whoosh | разовый | 0.62 | 44100 | -2.7 | проверен |
| Game/Audio/ui_tap | разовый | 0.10 | 44100 | -7.9 | проверен |
| Game/Audio/score | разовый | 0.55 | 44100 | -6.2 | проверен |
| Game/Audio/score_close | разовый | 0.75 | 44100 | -4.7 | проверен |
| Game/Audio/chain_lost | разовый | 0.55 | 44100 | -5.7 | проверен |
| Game/Audio/count | разовый | 0.28 | 44100 | -4.5 | проверен |
| Game/Audio/go | разовый | 0.70 | 44100 | -3.7 | проверен |
| Game/Audio/result | разовый | 1.30 | 44100 | -6.1 | проверен |
| Game/Audio/record | разовый | 1.90 | 44100 | -5.3 | проверен |

## Шрифты

| Файл | Лицензия | Где используется |
|---|---|---|
| Play Bold | OFL-1.1, `ArtSource/fonts/LICENSE-Play.txt` | цифры, заголовки, дорожные знаки, номера |
| Manrope SemiBold | OFL-1.1, `ArtSource/fonts/LICENSE-Manrope.txt` | текст интерфейса |
