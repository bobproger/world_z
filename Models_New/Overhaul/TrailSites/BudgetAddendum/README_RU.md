# TrailBudgetAddendum

Применять после trail-sites.patch. Не заменяет его, не меняет модели, взаимодействия, сетку, профили качества, пороги бюджета или код игровых систем. Исправляет реально воспроизведённый регресс FieldTests.TriangleBudgetHoldsOnTheRealMap: KD_TR_TornDryingNet отсутствовал в списке тестового каталога (индекс −1).

- В канонический Assets/Kingdom/Map/Asset_Catalog.json дописаны ровно три реальные модели (3 LOD, measured FBX triangles, world bounds с округлением радиуса вверх на миллиметр). Старые 76 записей и их индексы не изменены. Старый Assets/Veyrholm/MapData/Asset_Catalog.json не изменяется: он лишь fallback.
- FieldTests использует TestMap.Files.Text("Asset_Catalog.json") (тот же canonical override/fallback, что ContentBuilder и MapData), а не жестко привязанный старый путь. Прежние проверки, сцены, пороги 210000/250000 и расчёт не менялись. Дополнительный запрет duplicate entry и тест exact costs.
- ContentBuilder уже регистрирует эти 3 модели по одному разу в Models(), по 3 исходных FBX. Каталог используется для статического учета/совместимости, не вызывает вторую регистрацию. FieldRenderer.Batches по-прежнему вычисляет реальный count через GetIndexCount(0)/3. Исходные bytes совпадают с финальным замороженным Art. 
- Before FAIL index -1, after 7/7 полных FieldTests PASS. Peak: Low 166030, Medium 187407, High 223588; high p95 193754. Это выборочная оценка исходного теста, не измеренный FPS и не измеренный GPU кадр.

Установка: git apply --check trail-budget-addendum.patch затем git apply trail-budget-addendum.patch из корня checkout. Для OldFord нужен отдельный old-ford-budget-addendum.patch после OldFord. Unity Player/Editor APK и сеть не запускались.

Прямой дополнительный probe: реальные FBX/MeshBaker дают ровно заявленные в каноническом каталоге triangle counts и соответствующие пути, 9/9 PASS. Evidence/catalog-art-probe.log.
