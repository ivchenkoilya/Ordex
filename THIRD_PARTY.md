# Компоненты и лицензии

Проверенные варианты для этой сборки перечислены в проектах .csproj и mobile/app/build.gradle. Их совместимость проверяется компиляцией и тестами. Это зафиксированный набор, обновление отдельных версий требует повторного прогона.

| Компонент | Условия и назначение |
|---|---|
| [.NET 10 LTS](https://dotnet.microsoft.com/platform/support/policy), [WPF](https://github.com/dotnet/wpf), [ASP.NET Core](https://github.com/dotnet/aspnetcore) | MIT, дополнительные условия отдельных компонентов в файлах дистрибутива. Рабочий стол и HTTPS |
| [Microsoft.Data.Sqlite 10.0.16](https://www.nuget.org/packages/Microsoft.Data.Sqlite/10.0.16) | MIT, [SQLitePCLRaw](https://github.com/ericsink/SQLitePCL.raw) Apache 2.0, Copyright 2014–2024 SourceGear, LLC. [SQLite](https://sqlite.org/copyright.html) public domain |
| [QRCoder 1.9.0](https://github.com/codebude/QRCoder) | MIT. Raffael Herrmann и Shane Krueger. Кодирование QR |
| [Kotlin](https://github.com/JetBrains/kotlin), [Compose, Room, DataStore, Activity, Lifecycle](https://android.googlesource.com/platform/frameworks/support/) | Apache 2.0, JetBrains и Android Open Source Project |
| [OkHttp](https://github.com/square/okhttp), [Okio](https://github.com/square/okio) | Apache 2.0, Square. HTTP и WebSocket |
| [ZXing](https://github.com/zxing/zxing), [ZXing Android Embedded](https://github.com/journeyapps/zxing-android-embedded) | Apache 2.0, ZXing authors и JourneyApps. Сканирование QR |
| [NSIS](https://nsis.sourceforge.io/License) | Инструмент упаковки. Условия zlib/libpng и лицензии компонентов установщика |
| [FFmpeg](https://ffmpeg.org/legal.html) | Отдельная установка по выбору пользователя. Бинарные файлы и кодеки FFmpeg в ORDEX не включены. Конкретная лицензия зависит от сборки |
| [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) и NVIDIA SMI | Не входят в пакет. Считываются доступные локальные показатели |

Сборщик Windows переносит тексты лицензий среды и QRCoder в папку notices. APK включает Apache-2.0.txt в assets. Перед публичным выпуском следует сверить все транзитивные зависимости и уведомления с конкретными подписываемыми бинарными файлами.
