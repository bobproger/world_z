# Сборка и запуск

Игра лежит в папке `KingdomOfTheDead/`. Это обычный проект Unity: URP, Android, без сторонних пакетов и без интернета.

## Что нужно

- Unity **6000.3.31f1** (6.3 LTS) с модулем **Android Build Support** вместе с Android SDK, NDK и OpenJDK. Добавляется в Unity Hub: Installs → шестерёнка → Add modules.
- Около 6 ГБ места: исходники 240 МБ, остальное займёт папка `Library`.

## Первый запуск

1. Открой папку `KingdomOfTheDead` в Unity Hub. Первый импорт идёт несколько минут.
2. Редактор предложит собрать игру из ассетов. Согласись или выполни меню **Kingdom → 1. Собрать проект**.
3. Нажми Play. В редакторе управление такое: WASD, мышь, пробел, Shift, E, F, Q, R, H, Esc.

| Меню Kingdom | Что делает |
|---|---|
| 1. Собрать проект | Настройки, материалы, сетки, сцена. Результат в `Assets/Kingdom/Generated`, папку можно удалить целиком и собрать заново |
| 2. Проверить | Сверяет оси, высоты, двери, рост, клипы и шейдеры с картой и правилами |
| 3. Собрать APK | `Builds/KingdomOfTheDead.apk`, ARM64, IL2CPP |
| 4. Автопрогон сценария | Играет сценарий приёмки сам и пишет протокол с кадрами |

Каждый шаг пишет отчёт в `Logs/kingdom.txt`. Если что-то не собралось, достаточно прислать этот файл.

## Сборка без окна редактора

```
Unity -batchmode -nographics -projectPath KingdomOfTheDead -buildTarget Android -executeMethod Kotd.EditorTools.ProjectBuilder.BuildAll -logFile build.log
```

| Метод | Что собирает |
|---|---|
| `BuildAll` | Проект и APK для телефона |
| `AssembleOnly` | Только проект |
| `BuildEmulator` | APK для эмулятора Android на компьютере: у него процессор x86_64, обычный APK там не пойдёт |
| `BuildDesktop` | Версию для компьютера, с ключом `-buildTarget Linux64` или `Win64` |

Код выхода 0 означает успех.

Первая сборка APK скачивает библиотеки Android с `dl.google.com` и `repo.maven.apache.org`. Если компьютер выходит в сеть через прокси, его адрес нужно указать в `~/.gradle/gradle.properties` строками `systemProp.https.proxyHost=…` и `systemProp.https.proxyPort=…`: настройки прокси самого Unity до Gradle не доходят.

## Установка на телефон

Скопируй APK на телефон и открой его. Android попросит разрешить установку из этого источника, потому что файл не из магазина. Через кабель: `adb install -r KingdomOfTheDead.apk`.

Нужен 64-битный телефон с Android 7.1 или новее. Если игра идёт рывками, поставь в настройках качество «Низкое».

## Автопрогон

Сам проходит путь из задания: лес → рубка → брод → Старый Брод → дом и добыча → сердце и стены → сохранение → ночь → рассвет → поражение. Нажимает те же команды, что и палец игрока.

- На телефоне: `adb shell am start -n com.kingdomofthedead.veyrholm/com.unity3d.player.UnityPlayerGameActivity --ez kotdAutopilot true`. Остальные ключи задаются так же, например `--ez kotdNights true`.
- На компьютере: `Kingdom.x86_64 -kotdAutopilot`. С `-kotdFast` время идёт равными шагами и рисуются только кадры для протокола: так прогон работает и без видеокарты.
- Десять ночей подряд: `Kingdom.x86_64 -kotdNights`.
- Жители: `Kingdom.x86_64 -kotdFolk`. Находит выживших в домах, приводит их к сердцу, раздаёт работы касанием, намечает планы и смотрит, как поселение живёт день, ночь и утро.

Протокол `autopilot/log.txt` и кадры лежат рядом с сохранениями. На телефоне это `/sdcard/Android/data/com.kingdomofthedead.veyrholm/files/autopilot`. Версия для компьютера выходит с кодом, равным числу непройденных проверок.

## Проверки без Unity

Из папки `KingdomOfTheDead/Tools/verify`, нужен только .NET SDK 8:

```
dotnet test Tests                              # правила игры
dotnet run --project DryRun -- -kotdAutopilot  # сценарий на замене движка
dotnet run --project DryRun -- screens 2400x1080
dotnet run --project DryRun -- doors
```

Замена движка ловит ошибки логики и порядка вызовов. Картинку, скорость и физику она не показывает: это проверяют только Unity и телефон.
