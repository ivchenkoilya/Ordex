# Сборка ORDEX

## Windows 10/11 x64

Нужны [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0), [Python 3.11+](https://www.python.org/downloads/windows/) и [NSIS 3](https://nsis.sourceforge.io/Download). Добавь dotnet, python и makensis в PATH. Запускай из корня репозитория в PowerShell. Используй чистый рабочий каталог. Папка artifacts/windows полностью попадает в установщик.

~~~powershell
dotnet --version
dotnet run --project desktop/Tests
dotnet run --project desktop/Desktop
~~~

Закрой запущенный экземпляр через трей перед обновлением. Для автономного установщика выполни следующую команду.

~~~powershell
./scripts/build-windows.ps1
~~~

Скрипт публикует self-contained win-x64, добавляет лицензии, составляет список файлов удаления и запускает NSIS. Результат находится в artifacts/ORDEX-Desktop-Setup.exe. Для проверки интерфейса в чистой учётной записи можно запустить artifacts/windows/Ordex.exe --smoke. Приложение откроет окно и сохранит в screens снимки всех девяти страниц. На личной учётной записи снимки могут содержать пути, имена устройств и историю. Не публикуй их без проверки.

## Android 11+

Потребуются JDK 17, [Gradle 8.13](https://gradle.org/releases/), Android SDK Platform 36, Build Tools 35.0.0 и Platform Tools. ANDROID_HOME должен указывать на SDK, JAVA_HOME на JDK. Корень Gradle-проекта находится в mobile. Отдельный Gradle Wrapper не требуется при установленной указанной версии Gradle.

~~~powershell
gradle -p mobile :app:testDebugUnitTest :app:assembleDebug
adb install -r mobile/app/build/outputs/apk/debug/app-debug.apk
~~~

Для своего подписанного пакета создай и сохрани личный ключ вне репозитория. При наличии ключа пропусти keytool.

~~~powershell
$env:ORDEX_KEYSTORE = "$HOME\ordex-signing.jks"
$env:ORDEX_ALIAS = "ordex"
keytool -genkeypair -keystore $env:ORDEX_KEYSTORE -alias ordex -keyalg RSA -keysize 3072 -validity 10000
./scripts/build-android.ps1
~~~

Пароли вводятся интерактивно. Путь результата — artifacts/ORDEX-Mobile.apk. Для установки поверх старой версии нужна та же подпись. При смене подписи потребуется удалить старый клиент, отозвать запись на ПК и провести сопряжение заново.

## Сборка из Linux

Используй те же версии SDK, NSIS 3 и Python 3. Linux позволяет собрать пакет WPF для Windows.

~~~bash
dotnet run --project desktop/Tests
dotnet publish desktop/Desktop -c Release -r win-x64 --self-contained true -o artifacts/windows -p:DebugType=None
python3 scripts/notices.py
python3 scripts/manifest.py
makensis scripts/installer.nsi
gradle -p mobile :app:testDebugUnitTest :app:assembleRelease
"$ANDROID_HOME/build-tools/35.0.0/apksigner" sign --ks "$ORDEX_KEYSTORE" --ks-key-alias "$ORDEX_ALIAS" --out artifacts/ORDEX-Mobile.apk mobile/app/build/outputs/apk/release/app-release-unsigned.apk
"$ANDROID_HOME/build-tools/35.0.0/apksigner" verify --verbose artifacts/ORDEX-Mobile.apk
~~~

## Проверка

Проверки GitHub Actions определены в .github/workflows/test.yml. CI запускает переносимый набор тестов на Windows, проверку WPF, сетевой сценарий с одноразовой базой на изолированной виртуальной машине и запуск Android на API 30. Закрытые ключи владельца для этого не нужны. Снимки UI доступны в артефактах соответствующего запуска. Проверка двух приложений на разных реальных устройствах описана в [матрице QA](docs/QA.md).
