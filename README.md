# OrdyCMS

Модульная headless CMS на C# и PostgreSQL. Разработка ведётся в `dev`.

## Стек

- .NET 11, ASP.NET Core, встроенный DI.
- EF Core 11 и Npgsql; SQL является источником схемы базы данных.
- Serilog через `Microsoft.Extensions.Logging.ILogger<T>`.
- React, TypeScript, Redux Toolkit, TanStack Query, Axios, Tailwind CSS и Vite.
- PostgreSQL 16 или новее.

## Структура

| Каталог | Назначение |
| --- | --- |
| `database/content` | Версионированные SQL-скрипты схемы `content` |
| `database/tests` | Проверки ограничений PostgreSQL |
| `src/OrdyCMS.Content.Persistence` | EF-модель, DI и SQL-миграции |
| `src/OrdyCMS.Content.Persistence/Generated` | Контекст и сущности из Scaffold-DbContext |
| `src/OrdyCMS.Content.Migrator` | Явное применение миграций |
| `src/OrdyCMS.Api` | HTTP API и health checks |
| `client` | React-клиент |
| `tests/OrdyCMS.Content.IntegrationTests` | Запись и чтение через EF с откатом транзакции |
| `scripts` | Команды миграции и scaffold |

## Схема content

Модель описывает собственные типы, свойства, ограничения и перечисления. Значения примитивов находятся в типизированных таблицах; объекты и массивы собираются связями между значениями. JSONB не используется как основное хранилище контента.

Иерархия «компонент - виджет - блок - страница» определяется пользовательской моделью. Имена этих сущностей не зашиты в структуру таблиц.

Опубликованная версия модели неизменяема. Изменения описываются следующей версией. Сложный объект записывается одной транзакцией; отложенные проверки контролируют целостность в конце транзакции.

## Запуск

Требуются SDK из `global.json`, PostgreSQL и Node.js, совместимый с `client/package.json`. Пример команд для cmd.exe:

```bat
set "ConnectionStrings__Content=Host=localhost;Port=5432;Database=ordycms;Username=ordycms;Password=<password>"
dotnet tool restore
powershell -NoProfile -File scripts\update-database.ps1
dotnet run --project src\OrdyCMS.Api
```

База `ordycms` должна существовать. Первичная миграция создаёт схему `content` и встроенные справочники; история хранится в `content_migrations`. API не применяет миграции при запуске.

```bat
cd client
npm ci
npm run dev
```

Vite направляет `/api` на `http://localhost:5100`. Публичный базовый URL клиента задаётся через `VITE_API_BASE_URL`; параметры доступа к PostgreSQL клиенту не передаются.

## Database-first

`Scaffold-DbContext` обновляет C#-модель по существующей базе. Изменения самой базы применяются SQL-миграциями.

1. Добавить следующий SQL-скрипт и соответствующую миграцию для `ContentMigrationDbContext`.
2. Применить миграцию через `scripts/update-database.ps1`.
3. Обновить контекст и сущности:

```bat
powershell -NoProfile -File scripts\scaffold-dbcontext.ps1
```

Скрипт читает `ConnectionStrings__Content`, получает только схему `content` и заменяет `Generated/Context` и `Generated/Entities`. Ручной код хранится вне `Generated`; строка подключения в сгенерированный код не включается.

Для Visual Studio установлен `Microsoft.EntityFrameworkCore.Tools`. Аналогичная команда в Package Manager Console:

```powershell
Scaffold-DbContext 'Name=ConnectionStrings:Content' Npgsql.EntityFrameworkCore.PostgreSQL -Project OrdyCMS.Content.Persistence -StartupProject OrdyCMS.Api -Schemas content -Context ContentDbContext -ContextDir Generated/Context -OutputDir Generated/Entities -Namespace OrdyCMS.Content.Persistence.Generated.Entities -ContextNamespace OrdyCMS.Content.Persistence.Generated.Context -NoOnConfiguring -Force
```

Повторный scaffold не меняет миграции. Отдельный migration context описывает SQL-миграции и не пытается выводить DDL из сгенерированной EF-модели. Триггеры, функции и встроенные справочники остаются в SQL; scaffold не воспроизводит их самостоятельно.

## Проверки

```bat
dotnet build OrdyCMS.slnx --configuration Release
cd client
npm run build
npm run lint
```

`/health` и `/api/health` проверяют процесс. `/health/ready` дополнительно проверяет соединение, применённые миграции и наличие схемы контента.
Для интеграционной проверки EF укажите отдельную тестовую базу с применённой миграцией:

```bat
set "ORDYCMS_TEST_CONNECTION=Host=localhost;Port=5432;Database=ordycms_test;Username=ordycms;Password=<password>"
dotnet run --project tests\OrdyCMS.Content.IntegrationTests
```

Тест сохраняет документ одним SaveChanges, принудительно проверяет отложенные ограничения, читает результат и откатывает транзакцию. Проверки SQL описаны в database/README.md.