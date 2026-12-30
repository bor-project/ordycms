using OrdyCMS.Content.Contracts;

namespace OrdyCMS.Content;

internal static class BuiltInFieldTypes
{
    private const string Basic = "basic";
    private const string Additional = "additional";

    private static readonly FieldCondition Many = When("many", "true");
    private static readonly FieldCondition Single = When("many", "false");
    private static readonly FieldCondition WithTime = When("format", "time", "datetime-local");

    private static readonly FieldControl[] Common =
    [
        new("name", "Название поля", Basic, 10, "text", Max: 160),
        new("code", "Код поля", Basic, 20, "text", Max: 117),
        new("required", "Обязательное поле", Basic, 30, "checkbox")
    ];

    private static readonly FieldChoice[] Autocomplete =
    [
        new("off", "Отключено"),
        new("on", "По выбору браузера")
    ];

    internal const int MaxMediaSizeMb = 20;
    private static readonly FieldChoice[] MediaChoices =
    [
        new("image", "Изображения"),
        new("video", "Видео"),
        new("audio", "Аудио"),
        new("document", "Документы")
    ];

    internal static IReadOnlyList<string> MediaKinds { get; } = MediaChoices.Select(choice => choice.Value).ToArray();

    internal static IReadOnlyList<FieldType> All { get; } =
    [
        Text(),
        Number(),
        Flag(),
        Date(),
        Options(),
        Media(),
        Email(),
        RichText(),
        Point(),
        Code(),
        Json()
    ];

    private static FieldCondition When(string key, params string[] values) => new(key, values);

    private static FieldControl Placeholder(int order) => new("placeholder", "Подсказка при вводе", Basic, order, "text");

    private static FieldControl Initial(int order) => new("initial", "Значение по умолчанию", Additional, order, "value");

    private static FieldControl[] TextBounds(int order)
    {
        var next = order + 10;
        return
        [
            new("min", "Мин. символов", Basic, order, "number", Min: 0, Group: "bounds"),
            new("max", "Макс. символов", Basic, next, "number", Min: 0, Group: "bounds")
        ];
    }

    private static FieldControl[] ItemBounds(int order)
    {
        var next = order + 10;
        return
        [
            new("manyMin", "Минимум значений", Additional, order, "number", Min: 0, Group: "manyBounds", When: Many),
            new("manyMax", "Максимум значений", Additional, next, "number", Min: 1, Group: "manyBounds", When: Many)
        ];
    }

    private static FieldControl Sortable(int order) => new("sortable", "Изменять порядок", Additional, order, "checkbox", When: Many);

    private static FieldType Media()
    {
        var controls = (FieldControl[])
        [
            .. Common,
            new("mediaTypes", "Допустимые форматы", Basic, 40, "multiselect", MediaChoices),
            new("maxSizeMb", "Макс. размер файла, МиБ", Basic, 50, "number", Min: 1, Max: MaxMediaSizeMb),
            new("many", "Несколько файлов", Additional, 10, "checkbox"),
            .. ItemBounds(20),
            Sortable(40)
        ];
        return new FieldType("media", "Медиа", controls);
    }

    private static FieldType Text()
    {
        var formats = (FieldChoice[])[new("short", "Одна строка"), new("long", "Несколько строк")];
        var autocomplete = (FieldChoice[])
        [
            .. Autocomplete,
            new("name", "Имя"),
            new("organization", "Организация"),
            new("tel", "Телефон"),
            new("url", "Адрес сайта")
        ];
        var controls = (FieldControl[])
        [
            .. Common,
            new("format", "Режим ввода", Basic, 40, "select", formats),
            .. TextBounds(50),
            Placeholder(70),
            new("autocomplete", "Автозаполнение", Additional, 10, "select", autocomplete),
            new("many", "Несколько значений", Additional, 20, "checkbox"),
            .. ItemBounds(30),
            Sortable(50),
            Initial(60),
            new("pattern", "Регулярное выражение", Additional, 70, "text")
        ];
        return new FieldType("text", "Текст", controls);
    }

    private static FieldType Number()
    {
        var formats = (FieldChoice[])[new("int", "Целое"), new("decimal", "Десятичное")];
        var controls = (FieldControl[])
        [
            .. Common,
            new("format", "Формат числа", Basic, 40, "select", formats),
            new("step", "Шаг изменения", Basic, 50, "number", Min: 0),
            new("min", "Минимум", Basic, 60, "number", Group: "bounds"),
            new("max", "Максимум", Basic, 70, "number", Group: "bounds"),
            Placeholder(80),
            new("many", "Несколько значений", Additional, 10, "checkbox"),
            .. ItemBounds(20),
            Sortable(40),
            Initial(50)
        ];
        return new FieldType("number", "Число", controls);
    }

    private static FieldType Flag()
    {
        var styles = (FieldChoice[])
        [
            new("switch", "Переключатель"),
            new("checkbox", "Флажок"),
            new("radio", "Кнопки «Да» и «Нет»")
        ];
        var controls = (FieldControl[])
        [
            .. Common,
            new("flagStyle", "Способ ввода", Basic, 40, "select", styles),
            Placeholder(50),
            Initial(10)
        ];
        return new FieldType("flag", "Логическое значение", controls);
    }

    private static FieldType Date()
    {
        var formats = (FieldChoice[])
        [
            new("date", "Дата"),
            new("time", "Время"),
            new("datetime-local", "Дата и время"),
            new("month", "Месяц")
        ];
        var zones = (FieldChoice[])
        [
            new("site", "Часовой пояс сайта"),
            new("user", "Часовой пояс редактора"),
            new("UTC", "UTC"),
            new("select", "Выбор при вводе")
        ];
        var intervals = (FieldChoice[])
        [
            new("1", "1 минута"),
            new("5", "5 минут"),
            new("15", "15 минут"),
            new("30", "30 минут"),
            new("60", "1 час")
        ];
        var controls = (FieldControl[])
        [
            .. Common,
            new("format", "Формат даты и времени", Basic, 40, "select", formats),
            new("timezone", "Часовой пояс", Basic, 50, "select", zones, When: WithTime),
            new("interval", "Интервал времени", Basic, 60, "select", intervals, When: WithTime),
            new("min", "Минимум", Basic, 70, "date", Group: "bounds"),
            new("max", "Максимум", Basic, 80, "date", Group: "bounds"),
            Placeholder(90),
            Initial(10)
        ];
        return new FieldType("date", "Дата и время", controls);
    }

    private static FieldType Options()
    {
        var appearances = (FieldChoice[])
        [
            new("select", "Список"),
            new("radio", "Радиокнопки", Single),
            new("checks", "Флажки", Many)
        ];
        var controls = (FieldControl[])
        [
            .. Common,
            new("pairs", "Варианты", Basic, 40, "pairs"),
            new("appearance", "Вид", Basic, 50, "select", appearances),
            Placeholder(60),
            new("many", "Несколько вариантов", Additional, 10, "checkbox"),
            Sortable(20),
            Initial(30),
            .. ItemBounds(40)
        ];
        return new FieldType("options", "Перечисление", controls);
    }

    private static FieldType Email()
    {
        var autocomplete = (FieldChoice[])[.. Autocomplete, new("email", "Электронная почта")];
        var controls = (FieldControl[])
        [
            .. Common,
            .. TextBounds(40),
            Placeholder(60),
            new("autocomplete", "Автозаполнение", Additional, 10, "select", autocomplete),
            Initial(20)
        ];
        return new FieldType("email", "Электронная почта", controls);
    }

    private static FieldType RichText()
    {
        var headings = (FieldChoice[])
        [
            new("none", "Без заголовков"),
            new("h2-h4", "H2 - H4"),
            new("h2-h6", "H2 - H6"),
            new("h1-h6", "H1 - H6")
        ];
        var controls = (FieldControl[])
        [
            .. Common,
            new("headings", "Заголовки", Basic, 40, "select", headings),
            new("bold", "Полужирный", Basic, 50, "checkbox"),
            new("italic", "Курсив", Basic, 60, "checkbox"),
            new("links", "Ссылки", Basic, 70, "checkbox"),
            new("lists", "Списки", Basic, 80, "checkbox"),
            new("quotes", "Цитаты", Basic, 90, "checkbox"),
            new("images", "Изображения", Basic, 100, "checkbox"),
            Placeholder(110),
            Initial(10)
        ];
        return new FieldType("rich", "Форматированный текст", controls);
    }

    private static FieldType Point()
    {
        var formats = (FieldChoice[])[new("decimal", "Десятичные градусы"), new("dms", "Градусы, минуты, секунды")];
        var controls = (FieldControl[])
        [
            .. Common,
            new("coordFormat", "Координаты", Basic, 40, "select", formats),
            new("precision", "Знаков после запятой", Basic, 50, "number", Min: 0, Max: 8),
            Placeholder(60),
            Initial(10)
        ];
        return new FieldType("point", "Координаты", controls);
    }

    private static FieldType Code()
    {
        var languages = (FieldChoice[])
        [
            new("javascript", "JavaScript"),
            new("typescript", "TypeScript"),
            new("html", "HTML"),
            new("css", "CSS"),
            new("sql", "SQL"),
            new("c#", "C#"),
            new("python", "Python"),
            new("markdown", "Markdown")
        ];
        var controls = (FieldControl[])
        [
            .. Common,
            new("language", "Язык", Basic, 40, "select", languages),
            new("lineNumbers", "Номера строк", Basic, 50, "checkbox"),
            new("wrapLines", "Перенос длинных строк", Basic, 60, "checkbox"),
            Placeholder(70),
            Initial(10)
        ];
        return new FieldType("code", "Код", controls);
    }

    private static FieldType Json()
    {
        var controls = (FieldControl[])
        [
            .. Common,
            new("jsonSchema", "JSON Schema", Basic, 40, "textarea"),
            Placeholder(50),
            Initial(10)
        ];
        return new FieldType("json", "JSON", controls);
    }
}
