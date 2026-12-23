[![Melan Browser — Windows](docs/melan.svg)](https://hikkinekko-droid.github.io/Melan-Browser/)

[![Release](https://img.shields.io/github/v/release/hikkinekko-droid/Melan-Browser?color=c4adff&style=flat-square)](https://github.com/hikkinekko-droid/Melan-Browser/releases/latest)
[![Setup downloads](https://img.shields.io/github/downloads/hikkinekko-droid/Melan-Browser/latest/Melan-Setup.exe?label=latest%20installer&color=7fe0cc&style=flat-square)](https://github.com/hikkinekko-droid/Melan-Browser/releases/latest)
[![Stars](https://img.shields.io/github/stars/hikkinekko-droid/Melan-Browser?color=ffcf86&style=flat-square)](https://github.com/hikkinekko-droid/Melan-Browser/stargazers)
[![GPLv3](https://img.shields.io/badge/license-GPLv3-b5a3f9?style=flat-square)](LICENSE)

**[Сайт / Website](https://hikkinekko-droid.github.io/Melan-Browser/)　·　[English](#english)　·　[Идеи / Ideas](https://github.com/hikkinekko-droid/Melan-Browser/discussions/categories/ideas)　·　[Планы / Roadmap](ROADMAP.md)**

# Melan Browser

Браузер для Windows 10 и 11 x64 на Microsoft Edge WebView2. Интерфейс написан на C# и HTML, CSS, JavaScript.

[Скачать установщик](https://github.com/hikkinekko-droid/Melan-Browser/releases/latest/download/Melan-Setup.exe) · [Переносимая сборка](https://github.com/hikkinekko-droid/Melan-Browser/releases/latest/download/Melan-Portable.exe) · [Все выпуски](https://github.com/hikkinekko-droid/Melan-Browser/releases)

<a href="docs/home-gallery.png"><img alt="Обои и виджеты Melan" src="docs/home-gallery.png" width="49%"></a>
<a href="docs/settings.png"><img alt="Производительность Melan" src="docs/settings.png" width="49%"></a>

## English

Melan is an open-source browser for **Windows 10 and 11 x64**, built with C# and Microsoft Edge WebView2. The browser interface is currently in Russian.

**[Download the installer](https://github.com/hikkinekko-droid/Melan-Browser/releases/latest/download/Melan-Setup.exe)** · [Portable build](https://github.com/hikkinekko-droid/Melan-Browser/releases/latest/download/Melan-Portable.exe) · [Try the wallpaper preview](https://hikkinekko-droid.github.io/Melan-Browser/?en)

- Arrange tabs on any edge, group related sites and view two pages side by side.
- Hide or reorder toolbar controls and customize your start page with wallpapers and widgets.
- Set per-site proxy rules and filter ads with MelanBlock. Extension support varies by WebView2 version.
- Melan checks GitHub for updates every six hours unless disabled. Installation requires confirmation. Release metadata is signed, but Windows may show an unknown publisher warning for the installer.

To build from source, follow the [PowerShell commands below](#build). To suggest a feature, use [Discussions](https://github.com/hikkinekko-droid/Melan-Browser/discussions). For bugs, [open an issue](https://github.com/hikkinekko-droid/Melan-Browser/issues/new) with reproduction steps and your Windows and Melan versions. Remove private data from screenshots.

## Возможности

- В настройках «Панели браузера» можно выбрать цвет каждой панели, ширину адресной строки и боковой панели, скрыть и переставить кнопки внутри левой и правой групп. Кнопка «По умолчанию» возвращает исходный вид.
- Панель вкладок размещается с любой стороны окна. Есть группы, разделение экрана, восстановление сессии и сон фоновых вкладок.
- На новой вкладке доступны свои обои, быстрые ссылки, заметки и системные виджеты.
- MelanBlock фильтрует запросы по локальному списку. Прокси можно включить для отдельных сайтов.
- Совместимость расширений зависит от WebView2. Некоторые функции сторонних магазинов и расширений могут быть недоступны.

<a id="updates"></a>

## Обновления

Начиная с 1.1.0 Melan проверяет последний стабильный выпуск на GitHub после запуска и каждые шесть часов. Проверку можно отключить в настройках. GitHub получает обычные сетевые данные запроса, включая IP и версию браузера. В запрос не включаются история, пароли и файлы профиля.

При наличии новой версии выберите обновление в меню или настройках. Melan проверяет подпись файла update.txt и SHA-256 установщика. Сохраните работу перед установкой. После подтверждения и проверки загрузки браузер закроется и запустит мастер установки. Для переносимой версии скачайте новый Melan-Portable.exe вручную.

Подпись метаданных обновления не заменяет подпись Windows Authenticode. При первом запуске Windows может показать предупреждение о неизвестном издателе.

<a id="build"></a>

## Сборка

В Windows x64 нужны .NET Framework 4.8, WebView2 Runtime и PowerShell. Распакуйте исходники в отдельную папку. Для версии 1.1.0 выполните в ней следующие команды.

```powershell
$url='https://github.com/hikkinekko-droid/Melan-Browser/releases/download/v1.1.0/Melan-Dependencies.zip'
Invoke-WebRequest -Uri $url -OutFile Melan-Dependencies.zip
if ((Get-FileHash Melan-Dependencies.zip).Hash -ne 'D82C9D351BE232276092C301020329B95CE4BB5D5A213F018AAF90B7AFBE6E42') { throw 'Checksum mismatch' }
Expand-Archive Melan-Dependencies.zip -DestinationPath . -Force
.\build.cmd
.\tests\Layout.ps1
.\tests\WebCheck.ps1
.\BuildInstaller.ps1
```

Последний шаг скачивает компилятор NSIS и загрузчик WebView2, проверяет их и создаёт установщик и переносимый EXE. Для сборки закрытый ключ не нужен.

При выпуске новой версии обновите номера в Melan.cs и Payload.nsh. После сборки владелец канала запускает SignRelease.ps1 и прикрепляет update.txt, update.sig и Melan-Setup.exe к стабильному выпуску с тегом вида v1.1.0. Для независимого форка замените repository.txt и release-public.xml своими данными или оставьте repository.txt пустым для отключения канала. Закрытый ключ хранится за пределами проекта.

## Лицензии

Исходный код Melan распространяется по [GNU GPL версии 3](LICENSE). Сторонние компоненты сохраняют свои лицензии.

- [Microsoft WebView2 SDK](https://www.nuget.org/packages/Microsoft.Web.WebView2) — условия и уведомления в папке licenses. WebView2 Runtime устанавливается отдельно.
- [sing-box 1.14.10](https://github.com/SagerNet/sing-box/releases/tag/v1.14.10) — [исходный код этой версии](https://github.com/SagerNet/sing-box/tree/v1.14.10), GPL-3.0-or-later. Поставляется отдельной программой с библиотекой libcronet.
- [HaGeZi Multi LIGHT](https://github.com/hagezi/dns-blocklists) — GPLv3. Снимок списка и лицензия входят в архив зависимостей.
