# OrdyCMS

Модульная headless CMS на C# и PostgreSQL. Разработка ведётся в `dev`.

[Доска OrdyCMS](http://192.168.1.137:9443/secure/RapidBoard.jspa?rapidView=4).

## Стек

- .NET 11, ASP.NET Core, встроенный DI.
- EF Core 11 и Npgsql; миграции строятся по Entity и конфигурации ContentDbContext.
- Serilog через `Microsoft.Extensions.Logging.ILogger<T>`.
- React, TypeScript, Redux Toolkit, TanStack Query, Axios, Tailwind CSS и Vite.
- PostgreSQL 16 или новее.

## Структура

| Каталог | Назначение |
| --- | --- |
| `src/database/tests` | Проверки ограничений PostgreSQL |
| `src/server/OrdyCMS.Data` | EF-модели Content и Media, DI и миграции |
| `src/server/OrdyCMS.Media` | Медиатека, файловое хранилище, кеш и публикация |
| `src/server/OrdyCMS.Content` | Создание схем, версии, чтение и правка контента |
| `src/server/OrdyCMS.Data/Entity` | Сущности из Scaffold-DbContext |
| `src/server/OrdyCMS.Data/Context` | Сгенерированный ContentDbContext |
| `src/server/OrdyCMS.Data/Model` | Проверки, значения по умолчанию и начальные справочники |
| `src/server/OrdyCMS.Data/Migrations` | C#-миграции EF и snapshot ContentDbContext |
| `src/server/OrdyCMS.Data/PostgreSql` | Операции миграций для функций, триггеров и отложенных FK |
| `src/server/OrdyCMS.Api` | HTTP API и health checks |
| `src/client` | React-клиент, ленивая маршрутизация и плагины |
| `src/server/tests/OrdyCMS.Content.IntegrationTests` | Запись, история версий и конкурентные транзакции EF |
| `src/server/tests/OrdyCMS.Content.Api.IntegrationTests` | HTTP-контракт, редактирование ветви и конфликты записи |
| `src/server/tests/OrdyCMS.Schema.Api.IntegrationTests` | Схемы через HTTP, рекурсивное переиспользование, конфликты и откат |
| `src/misc/scripts` | Команды миграции и scaffold |

Клиентский контракт расширений и пример подключения описаны в [src/client/README.md](src/client/README.md). Для нового типа поля используйте [описание настроек на сервере](src/server/OrdyCMS.Content/field-controls.md).

## Схема content

Модель описывает собственные типы, свойства, ограничения и перечисления. Значения примитивов находятся в типизированных таблицах; объекты и массивы собираются связями между значениями. JSONB не используется как основное хранилище контента.

Виджет состоит из полей. Типы полей определены в коде. Настройки полей и областей открываются в правой панели конструктора. Схема страницы описывает списки разрешённых виджетов, схема сайта определяет список страниц и общие области. Каждый экземпляр хранит свой состав и разметку.

Все 36 таблиц схемы имеют собственный первичный ключ `id bigint GENERATED ALWAYS AS IDENTITY`, включая таблицы связей и типизированных значений. Внутренние ссылки используют числовые ключи; `content_item.public_id` и `model_definition.public_id` служат стабильными внешними UUID. Последовательности растут в пределах таблицы одной базы, допускают пропуски и не задают порядок commit между серверами.

Модель работает только через `INSERT`. PostgreSQL запрещает `UPDATE`, `DELETE` и `TRUNCATE` всех таблиц `content`, а ContentDbContext отклоняет изменённые и удалённые Entity. Правка создаёт новые неизменяемые узлы и версии их предков; остальные узлы и литералы переиспользуются по прежним идентификаторам. При изменении одного виджета не создаются копии соседних виджетов и их поддеревьев.

`model_definition` объединяет версии схемы, `model_version` хранит номер версии, а `model_type` перечисляет точные версии типов в её составе. `content_item` объединяет версии экземпляра, а `content_revision` фиксирует используемую версию схемы и корень графа. Ссылки на версии типов и значений всегда точные; изменение активной схемы не меняет историю экземпляров.

Активная версия выбирается отдельным `INSERT` в `model_activation` или `content_activation`. Последняя запись по `sequence` задаёт выбор; ссылка `NULL` снимает его. Новая версия не переключает активную автоматически. Предыдущие выборы сохраняются. Номера версий и выбора назначаются под блокировкой соответствующего объекта, без изменения счётчиков в таблицах.

Версия и её новые узлы собираются одной транзакцией. Отложенные проверки контролируют целостность перед commit. После commit дополнять сохранённую версию нельзя. Пример структуры, правила переиспользования и запросы выбора описаны в [src/database/README.md](src/database/README.md).

## API контента

Модуль `OrdyCMS.Content` предоставляет операции через DI, а `/api/content` открывает их по HTTP. API создаёт схемы и их версии, читает историю и узлы, создаёт экземпляры, редактирует изменённую ветвь контента и записывает выбор активной версии. Идентификаторы и точные числовые значения передаются строками. Контракт и примеры запросов: [src/server/OrdyCMS.Content/README.md](src/server/OrdyCMS.Content/README.md).

В «Контенте» создайте и опубликуйте схемы виджета, страницы и сайта. В «Сайтах» создайте экземпляр от опубликованной схемы сайта. Добавляйте страницы и виджеты внутри родителя. Одна схема поддерживает разные скелетоны сайтов. Общие экземпляры доступны на вкладке «Статические». Подробнее в [инструкции клиента](src/client/README.md) и [описании API](src/server/OrdyCMS.Content/README.md).

## Медиа

Раздел `/media` хранит файлы, их названия и альтернативный текст. Создавайте вложенные папки и перетаскивайте файлы в область загрузки открытой папки. При перемещении файла его URL и публикация сохраняются. После загрузки откройте файл и нажмите «Опубликовать». В конструкторе выберите тип поля «Медиа». Укажите допустимые категории, размер и количество. В экземпляре можно выбрать опубликованный файл или загрузить новый через «Опубликовать и выбрать».

Отдельное приложение читает метаданные по `GET /api/media/{publicId}/published` и использует поле `url` для получения файла. Для отпечатка изображения добавьте к файловому URL `?width=800&format=webp&quality=85`. Сервер создаст копию при первом запросе. Без параметров URL отдаёт оригинал. Настройки хранения, кеширования, версий и список методов приведены в [описании модуля](src/server/OrdyCMS.Media/README.md).

## Запуск

Требуются SDK из `global.json`, PostgreSQL и Node.js, совместимый с `src/client/package.json`. База и роль PostgreSQL должны существовать до применения миграции.

API в окружении `Development` читает `ConnectionStrings:Content` из User Secrets с идентификатором `OrdyCMS.Api`. Настройте подключение один раз для своей учётной записи на каждой машине, из корня репозитория:

```shell
dotnet user-secrets set --project src/server/OrdyCMS.Api "ConnectionStrings:Content" "Host=localhost;Port=5432;Database=ordycms;Username=ordycms;Password=<password>"
```

Укажите адрес своей базы и пароль роли. User Secrets хранятся в профиле пользователя вне репозитория. Настройка применяется и при `dotnet run`, и при запуске API из VS Code с профилем `http`. Переменная окружения `ConnectionStrings__Content`, если задана, имеет приоритет над User Secrets.

Команды миграции и scaffold отдельно читают `ConnectionStrings__Content` из окружения своего процесса. Перед первым запуском примените миграцию. Пример для cmd.exe:

```bat
set "ConnectionStrings__Content=Host=localhost;Port=5432;Database=ordycms;Username=ordycms;Password=<password>"
dotnet tool restore
powershell -NoProfile -File src\misc\scripts\update-database.ps1
set "ConnectionStrings__Content="
dotnet run --project src\server\OrdyCMS.Api
```

Для macOS и Linux, из корня репозитория:

```bash
export ConnectionStrings__Content='Host=localhost;Port=5432;Database=ordycms;Username=ordycms;Password=<password>'
dotnet tool restore
bash src/misc/scripts/update-database.sh
unset ConnectionStrings__Content
dotnet run --project src/server/OrdyCMS.Api
```

После миграции примеры снимают переменную только в текущем процессе, чтобы API использовал настроенные User Secrets. Скрипты вызывают `dotnet ef database update` сначала для `ContentDbContext`, затем для `MediaDbContext` из проекта `OrdyCMS.Data`. Контексты используют схемы `content` и `media` с отдельными историями `content_migrations` и `media_migrations`. API не применяет миграции при запуске.

```shell
cd src/client
npm ci
npm run dev
```

Vite направляет `/api` на `http://localhost:5100`. Публичный базовый URL клиента задаётся через `VITE_API_BASE_URL`; параметры доступа к PostgreSQL клиенту не передаются.

## Отладка в VS Code

Откройте корневую папку `ordycms` и установите рекомендованное расширение C# Dev Kit. Перед первым запуском клиента выполните задачу `client:restore` через `Terminal → Run Task` или `npm ci` в `src/client`.

В `Run and Debug` (`Ctrl+Shift+D`) выберите конфигурацию и нажмите `F5`:

| Конфигурация | Запуск |
| --- | --- |
| `Server` | Сборка Debug и отладка API на `http://localhost:5100` |
| `Client` | Vite и отладка React/TypeScript в Chrome на `http://localhost:5173` |
| `Server and client` | Сборка и отладка API, затем запуск клиента после готовности сервера |

Для отладки клиента нужен установленный Chrome. VS Code открывает его после запуска Vite. При остановке отладки клиента завершаются Vite и браузер. Для остановки всей связки завершите отладку `Server and client`.

### Локальные настройки F5

По умолчанию клиент открывается на `http://localhost:5173`. В `src/client/.env.debug.local` можно задать `ORDYCMS_DEBUG_URL` с адресом страницы и параметрами запроса. Для сетевого адреса нужен настроенный на машине проброс порта на `127.0.0.1`. При запущенном просмотре с заголовком `X-OrdyCMS-Preview: 1` Vite слушает порт 5173, а просмотр перенаправляет запросы в отладочный клиент. Без просмотра Vite использует порт из URL.

Клиент обращается к API на `http://localhost:5100`. Если при старте отладки соединение отклонено, клиент может использовать адрес `ORDYCMS_PREVIEW_API` из того же файла. Явно заданный `API_PROXY_TARGET` имеет приоритет.

Профиль API `http` задаёт окружение `Development`. Подключение к PostgreSQL берётся из User Secrets или переменной `ConnectionStrings__Content`. Только для `Server and client` его можно переопределить в `.local/appsettings.Debug.json` в разделе `ConnectionStrings` по ключу `Content`. Оба локальных файла исключены из Git. Миграции применяются отдельной командой с `ConnectionStrings__Content` в окружении терминала.

## Database-first

`Scaffold-DbContext` обновляет Entity и ContentDbContext по эталонной базе. На этапе первичной разработки команда без имени миграции пересобирает единственную `InitialContent` по обновлённой модели. Неизменённая модель оставляет миграцию на месте. База самим scaffold не удаляется.

1. Изменить схему в отдельной эталонной базе и указать её в `ConnectionStrings__Content`.
2. Обновить Entity, ContentDbContext и начальную миграцию:

```powershell
powershell -NoProfile -File src/misc/scripts/scaffold-dbcontext.ps1
```

```bash
bash src/misc/scripts/scaffold-dbcontext.sh
```

3. В одноразовой базе для разработки пересоздать зависимые схемы `media`, `media_migrations`, а затем `content` и `content_migrations` и применить initial через `update-database.ps1` или `update-database.sh`. Остальные схемы общей базы сохраняются. Порядок описан в [src/database/README.md](src/database/README.md).

Инкрементальная миграция создаётся только по отдельному запросу: параметр PowerShell `-MigrationName AddContentFeature` или аргумент Bash `AddContentFeature` явно включает этот режим.

Обе версии скриптов запускаются из любого каталога. В Bash путь к .NET задаётся через `DOTNET_PATH`. Скрипты получают только схему `content`, заменяют generated `Context` и `Entity`, собирают модель и обновляют миграцию со snapshot. При ошибке восстанавливаются предыдущие C#-файлы. Ручная конфигурация в `Model`, операции PostgreSQL и DI сохраняются; строка подключения в сгенерированный код не включается.

Таблицы, столбцы, ключи, индексы, CHECK и справочники создаются операциями EF из C#-модели. Функции, триггеры и отложенные FK описаны типизированными C#-операциями миграций с генератором SQL для PostgreSQL. Начальная миграция не читает внешние SQL-файлы. При пересоздании начальной схемы обновляются C#-определения её поведения. Scaffold таблиц не импортирует тела функций и триггеров.

CHECK, начальные справочники и дополнительные значения по умолчанию определены в `Model/ContentDbContextConfiguration.cs`; при их изменении обновляется эта конфигурация. Встроенные справочники защищены триггерами неизменяемости. Расширение справочников выполняется через новые записи с явным управлением триггером добавления. Старые записи сохраняются; `UpdateData` и `DeleteData` для модели не используются.

## Проверки

```bat
dotnet build OrdyCMS.slnx --configuration Release
cd src\client
npm run build
npm run lint
```

Проверка отмены HTTP-запросов без PostgreSQL:
```shell
dotnet run --project src/server/tests/OrdyCMS.Content.Api.IntegrationTests --configuration Release -- --request-cancellation
```

`/health` и `/api/health` проверяют процесс. `/health/ready` дополнительно проверяет соединение, применённые миграции и наличие схемы контента.
Для интеграционной проверки EF укажите отдельную тестовую базу с применённой миграцией:

```bat
set "ORDYCMS_TEST_CONNECTION=Host=localhost;Port=5432;Database=ordycms_test;Username=ordycms;Password=<password>"
dotnet run --project src\server\tests\OrdyCMS.Content.IntegrationTests
dotnet run --project src\server\tests\OrdyCMS.Content.Api.IntegrationTests
dotnet run --project src\server\tests\OrdyCMS.Schema.Api.IntegrationTests
dotnet run --project src\server\tests\OrdyCMS.Media.IntegrationTests
```

Используется только отдельная временная тестовая база: проверки реальных commit и конкурентной записи оставляют тестовые версии. Тесты проверяют запись графа, переиспользование неизменённых узлов, запрет изменения сохранённых версий, историю активаций и конкурентную запись. Отдельный HTTP-проект схем проверяет типы, ограничения, перечисления, рекурсивные группы, восстановление старых снимков и сохранение схемы существующего контента. Проверки SQL выполняются с откатом и описаны в [src/database/README.md](src/database/README.md).
