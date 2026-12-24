# OldFordBudgetAddendum

Применять после trail-budget-addendum.patch И old-ford.patch. Совместим с финальными OldFord Art v2, содержащими крепления белья на верёвке. Не заменяет OldFord и не добавляет игровой контент.

- До коррекции FieldTests.TriangleBudgetHoldsOnTheRealMap падал на KD_OF_SilentBell index −1 даже после TrailBudgetAddendum. В canonical Assets/Kingdom/Map/Asset_Catalog.json дописаны ровно три модели с точными FBX triangle counts. Предыдущие 79 записей и индексы сохранены; всего 82 уникальных entries. Legacy каталог не меняется.
- Новая строгая проверка exact costs и единственной регистрации; ни одна существующая проверка/сцена/LOD или порог 210000/250000 не ослаблены.
- Runtime ContentBuilder.Models() уже содержит 3 модели ровно по одному разу, с тремя исходными FBX; FieldRenderer.Batches читает реальный GetIndexCount(0)/3, каталог не порождает лишние ModelEntry. Статический аудит регистрации и проверка фактических FBX bytes пройдены. 
- FBX v2: Bell 1730/1134/564; Linen 1378/744/224; Cradle 868/592/428, 7662 triangles across 9 files, LOD0 3976. Общий 1024² atlas; calibrated bounds, UV, radii PASS.
- После исправления 21/21 тестов: полный FieldTests + TrailStory, OldFordStory, Exploration, SiteCards. Peak original budget estimates Low 166030, Medium 187999, High 224180; high p95 193807. Это выборочная оценка теста, не FPS/GPU.
- Старые файлы карты, лут и NPC без изменений; ни один runtime регистрационный участок не менялся.

Установка: git apply --check old-ford-budget-addendum.patch затем git apply old-ford-budget-addendum.patch из корня checkout. Unity Player/Editor/Android APK, сеть и PhysX не запускались.

Прямой дополнительный probe: реальные FBX/MeshBaker дают ровно заявленные в каноническом каталоге triangle counts и соответствующие пути, 9/9 PASS. Evidence/catalog-art-probe.log.
