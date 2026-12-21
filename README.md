![Heroes Arena · Aurora · Два бастиона](Aurora.jpg)

# Heroes Arena · Игра с другом

[Последний выпуск](https://github.com/fedorchutakov777-cpu/heroes-arena-downloads/releases/latest)  ·  [Все версии](https://github.com/fedorchutakov777-cpu/heroes-arena-downloads/releases)

### [Скачать Heroes Arena для Windows](https://github.com/fedorchutakov777-cpu/heroes-arena-downloads/releases/latest/download/HeroesArena-Download.exe)

**Сборка 57** · Windows 10/11 x64 · DirectX 12 · архив 5,20 ГБ · 12 ГБ свободного места

Доступ открыт всем. Для скачивания не нужны пароль и аккаунт GitHub. Для совместной игры нужны два компьютера с настольным Steam и **одинаковая сборка**.

1. Запустите загрузчик (214 КиБ), выберите постоянную папку и нажмите **«Скачать»**. При обрыве откройте загрузчик снова и выберите ту же папку.
2. После проверки SHA-256 нажмите **«Извлечь все»** и выберите новую папку. Если открылся Проводник, нажмите правой кнопкой на выделенный ZIP и выберите **«Извлечь все»**.
3. В новой папке запустите `Setup-HeroesArena.exe`. Мастер сверит файлы и предложит ярлыки. **Сохраните распакованную папку** — игра запускается прямо из неё. После установки ZIP можно удалить.

Загрузчик рассчитан на .NET Framework 4.8 и не подписан цифровым сертификатом. Если Windows предупреждает о неизвестном издателе, используйте ручной способ ниже. Отключать защиту Windows не нужно.

### Скачать вручную без загрузчика

**[Часть 1](<https://github.com/fedorchutakov777-cpu/heroes-arena-downloads/releases/download/v57/HeroesArena-57-Win64-Full.zip.001>)**  ·  **[Часть 2](<https://github.com/fedorchutakov777-cpu/heroes-arena-downloads/releases/download/v57/HeroesArena-57-Win64-Full.zip.002>)**  ·  **[Часть 3](<https://github.com/fedorchutakov777-cpu/heroes-arena-downloads/releases/download/v57/HeroesArena-57-Win64-Full.zip.003>)**

Сохраните все три части в одной папке на NTFS или exFAT без переименования. Откройте **только `.001`** в [7-Zip](https://www.7-zip.org/), нажмите **«Извлечь»** и выберите новую папку. Программа сама прочитает остальные части. Запустите `Setup-HeroesArena.exe` рядом с папкой `Heroes Arena`.

### Сыграть вдвоём

* Войдите в разные аккаунты Steam, добавьте друг друга в друзья и откройте **«Heroes Arena — с другом»**. Проверьте номер сборки внизу окна.
* Хозяин выбирает героя и режим, нажимает **«Создать комнату»** и отправляет код другу в личном сообщении.
* Друг выбирает героя, вставляет код и нажимает **«Войти по коду»**. Хозяин проверяет имя и нажимает **«Начать матч»**.
* Оставьте Steam и лаунчер открытыми до конца игры. Матч идёт на компьютере хозяина. В статусе Steam может отображаться **Spacewar** из-за тестового AppID 480.

Для совместной тренировки выберите тренировочный зал. В дуэли и командных матчах вы играете друг против друга. Для одиночной игры есть кнопка «Играть одному».

Встроенная памятка о закрытом тесте относится к первой раздаче этой сборки. Клиент доступен публично. Код комнаты сообщайте только другу.

### Проверка

| Файл | SHA-256 |
| --- | --- |
| Загрузчик | `470e3502a2342e04b81221078c9065a63fe1fc9cd237726eaaa947310d5f5516` |
| Объединённый ZIP | `c46e1220c559dc0de7fb3aa5521344b746e3edbf232c89a7c9e58c9c6a37f437` |

[Контрольные суммы частей](https://github.com/fedorchutakov777-cpu/heroes-arena-downloads/releases/download/v57/SHA256SUMS.txt) · [Инструкция в TXT](https://github.com/fedorchutakov777-cpu/heroes-arena-downloads/releases/download/v57/README-RU.txt) · [Список блоков](https://github.com/fedorchutakov777-cpu/heroes-arena-downloads/releases/download/v57/CLIENT.json)

Файлы **Source code** и **Code → Download ZIP** содержат только исходники загрузчика и материалы страницы. Для установки игры выберите ссылку вверху или три части архива.

<details>
<summary>Сборка загрузчика и командная строка</summary>

Исходный код загрузчика находится в `Download.cs`. Манифест `CLIENT.json` встроен в программу при компиляции. Загрузчик запрашивает файлы с GitHub Releases, проверяет блоки по 8 МиБ и итоговый SHA-256, открывает мастер распаковки Windows по кнопке «Извлечь все». Установщик пользователь запускает отдельно.

В Windows x64 с .NET Framework 4.8 выполните `Build.cmd`. Сборка выпускает `HeroesArena-Download.exe` в той же папке. В PowerShell укажите свою папку вместо D:\Games. Код возврата 0 означает успех.

```powershell
$dir = 'D:\Games'
$proc = Start-Process -FilePath '.\HeroesArena-Download.exe' -ArgumentList '--fetch', ('"' + $dir + '"') -WindowStyle Hidden -Wait -PassThru
$proc.ExitCode
```

Команда `--verify` принимает путь к папке и проверяет уже скачанный ZIP.

</details>
