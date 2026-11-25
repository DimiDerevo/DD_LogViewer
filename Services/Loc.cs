using System.ComponentModel;

namespace DD_LogViewer.Services;

public sealed class Loc : INotifyPropertyChanged
{
    public static Loc Instance { get; } = new();

    private string _language = "en";

    public string Language
    {
        get => _language;
        set
        {
            var normalized = string.Equals(value, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ru";
            if (_language == normalized) return;
            _language = normalized;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ToggleButtonLabel)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            LanguageChanged?.Invoke();
        }
    }

    public string ToggleButtonLabel => _language == "ru" ? "🌐 EN" : "🌐 RU";

    public event Action? LanguageChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    public string this[string key] => Get(key);

    public static string T(string key) => Instance.Get(key);

    public static string F(string key, params object[] args) => string.Format(Instance.Get(key), args);

    public string Get(string key)
    {
        var dict = _language == "en" ? En : Ru;
        if (dict.TryGetValue(key, out var val))
            return val;
        if (En.TryGetValue(key, out var fallback))
            return fallback;
        return key;
    }

    private static readonly Dictionary<string, string> Ru = new(StringComparer.Ordinal)
    {
        // Top toolbar
        ["BtnOpenRpt"] = "📂 Открыть RPT",
        ["BtnLatestRpt"] = "⚡ Последний RPT",
        ["TipLatestRpt"] = "Открыть самый свежий RPT из AppData\\Local\\Arma 3",
        ["TipRecentRpts"] = "Недавние RPT файлы Arma 3",
        ["BtnReload"] = "↻ Обновить",
        ["TipReload"] = "Перечитать файл (F5)",
        ["ChkFollow"] = "Следить (live)",
        ["TipFollow"] = "Автоматически обновлять при записи новых строк Arma 3",
        ["LblContext"] = "Соседние строки:",
        ["TipContext"] = "Сколько соседних строк показывать вокруг каждого совпадения по умолчанию",
        ["BtnCollapseGaps"] = "Свернуть раскрытые",
        ["TipCollapseGaps"] = "Свернуть все вручную раскрытые промежутки",
        ["LblWrap"] = "Перенос:",
        ["TipWrap"] = "Режим переноса длинных строк (Word Wrap)",
        ["WrapOff"] = "Выкл",
        ["WrapFit"] = "По окну",
        ["WrapChars"] = "По символам",
        ["TipWrapChars"] = "Максимум символов в строке (40–500)",
        ["TipLangToggle"] = "Переключить язык интерфейса (RU / EN)",

        // Search bar
        ["LblSearch"] = "🔍 Поиск:",
        ["TipRegex"] = "Регулярное выражение (Regex)",
        ["TipCase"] = "Учитывать регистр",
        ["BtnMatchesOnly"] = "Только совпадения",
        ["TipMatchesOnly"] = "Скрывать строки, не подходящие под поиск (с показом соседних строк как на GitHub)",
        ["TipPrevHit"] = "Предыдущее совпадение (Shift+F3)",
        ["TipNextHit"] = "Следующее совпадение (F3)",
        ["TipClearSearch"] = "Очистить поиск",
        ["SearchZeroHits"] = "0 совп.",

        // Sidebar
        ["BtnAll"] = "Все",
        ["BtnNone"] = "Ничего",
        ["BtnNoneShort"] = "Нет",
        ["BtnOnlyErrors"] = "Только ошибки",
        ["HdrSystem"] = "СИСТЕМНЫЕ КАТЕГОРИИ (▸ ПОДФИЛЬТРЫ)",
        ["HdrUncategorized"] = "НЕ ПОПАЛИ НИ ПОД ОДИН ФИЛЬТР",
        ["HdrCustom"] = "СВОИ ФИЛЬТРЫ",
        ["BtnAddCustom"] = "+ Добавить",
        ["HintEmptyCustom"] = "Нажмите «+ Добавить» или «+» на любой категории, чтобы создать вложенный фильтр.",
        ["HdrMods"] = "МОДЫ",
        ["TipModSearch"] = "Фильтр списка модов...",
        ["TipExpand"] = "Раскрыть / свернуть вложенные фильтры",
        ["TipAddChild"] = "Добавить вложенный фильтр внутри этой категории",
        ["TipSolo"] = "Показать только эту категорию / подфильтр",
        ["TipEdit"] = "Редактировать",
        ["TipDelete"] = "Удалить",

        // Context menu
        ["MenuCopy"] = "Копировать выделенные строки (Ctrl+C)",
        ["MenuExpand5"] = "Показать ±5 соседних строк вокруг этой",
        ["MenuExpand20"] = "Показать ±20 соседних строк вокруг этой",
        ["MenuCreateFilter"] = "Создать свой фильтр из этой строки / тега...",
        ["MenuCreateExclude"] = "Создать исключающий фильтр (скрывать похожие)...",
        ["PrefixHide"] = "Скрыть: ",

        // Empty state & status
        ["EmptyTitle"] = "Перетащите .rpt файл сюда или нажмите «Открыть RPT»",
        ["EmptySubtitle"] = "Утилита автоматически определит категории модов, многострочные блоки движка и вложенные теги.",
        ["StatusNoFile"] = "Файл не загружен",
        ["StatusFileLoaded"] = "{0}  ({1:F2} MB)  •  загружено за {2} мс",
        ["StatusStats"] = "Всего: {0:N0}  |  Совпало: {1:N0}  |  Контекст: {2:N0}  |  Скрыто: {3:N0}  |  {4} мс",

        // Gap rows
        ["GapOne"] = "Скрыта 1 строка ({0})",
        ["GapMany"] = "Скрыто {0} строк ({1}–{2})",
        ["GapShowAll"] = "↕ Показать все ({0})",
        ["TipGapDown"] = "Раскрыть 10 строк вниз от предыдущего блока",
        ["TipGapAll"] = "Показать все скрытые строки в этом промежутке",
        ["TipGapUp"] = "Раскрыть 10 строк вверх от следующего блока",

        // System categories
        ["CatErrors"] = "Ошибки (Errors)",
        ["CatErrorsSqf"] = "SQF / Скрипты",
        ["CatErrorsOther"] = "Прочие ошибки",
        ["CatWarnings"] = "Предупреждения (Warnings)",
        ["CatEngine"] = "Движок / Конфиги (Engine)",
        ["CatEngineConfig"] = "Конфиги / CfgPatches",
        ["CatEngineStrings"] = "Локализация (Stringtable)",
        ["CatEngineAssets"] = "Модели / Анимации / Звук / Классы",
        ["CatStartup"] = "Запуск и система (Startup)",
        ["CatStartupHeader"] = "Шапка и DLC",
        ["CatStartupAddons"] = "Loaded Addons (PBO)",
        ["CatStartupMods"] = "List of Mods",
        ["CatStartupHardware"] = "Оборудование (DX11 / Audio / Joystick)",
        ["CatStartupEmpty"] = "Пустые строки / разделители",
        ["CatUncategorized"] = "Без категории (прочие)",

        // Filter Editor Dialog
        ["DlgTitle"] = "Свой фильтр",
        ["DlgParent"] = "Родительская категория (для вложенного фильтра)",
        ["DlgRootOption"] = "(Корневой фильтр — без родителя)",
        ["DlgName"] = "Название фильтра",
        ["DlgPattern"] = "Паттерн (подстрока или Regex)",
        ["DlgRegex"] = "Регулярное выражение (Regex)",
        ["DlgIgnoreCase"] = "Игнорировать регистр",
        ["DlgExclude"] = "Исключающий фильтр (скрывать совпавшие строки)",
        ["DlgColor"] = "Цвет метки",
        ["DlgCancel"] = "Отмена",
        ["DlgSave"] = "Сохранить",
        ["DlgMatchCat"] = "Совпадений в категории: {0}",
        ["DlgMatchLog"] = "Совпадений в логе: {0}",
        ["DlgRegexErr"] = "Ошибка Regex",
        ["DlgErrNoName"] = "Укажите название фильтра.",
        ["DlgErrNoPattern"] = "Укажите паттерн для поиска.",
        ["DlgErrBadRegex"] = "Некорректное регулярное выражение: {0}",
        ["PrefixSys"] = "[Системные] ",
        ["PrefixMod"] = "[Мод] ",
        ["PrefixCustom"] = "[Свой] ",

        // Dialogs / errors
        ["OpenDlgTitle"] = "Открыть лог Arma 3 (.rpt)",
        ["ErrOpenTitle"] = "Ошибка открытия RPT",
        ["ErrOpenBody"] = "Не удалось открыть файл:\n{0}",
        ["InfoNoRpt"] = "Файлы .rpt не найдены в:\n{0}",
        ["ErrUnhandledTitle"] = "DD_LogViewer — Ошибка",
        ["ErrUnhandledBody"] = "Непредвиденная ошибка:\n{0}\n\n{1}"
    };

    private static readonly Dictionary<string, string> En = new(StringComparer.Ordinal)
    {
        // Top toolbar
        ["BtnOpenRpt"] = "📂 Open RPT",
        ["BtnLatestRpt"] = "⚡ Latest RPT",
        ["TipLatestRpt"] = "Open the newest RPT from AppData\\Local\\Arma 3",
        ["TipRecentRpts"] = "Recent Arma 3 RPT files",
        ["BtnReload"] = "↻ Reload",
        ["TipReload"] = "Reload current file (F5)",
        ["ChkFollow"] = "Follow (live)",
        ["TipFollow"] = "Auto-reload when Arma 3 writes new lines",
        ["LblContext"] = "Context lines:",
        ["TipContext"] = "Default number of neighbor lines shown around each match",
        ["BtnCollapseGaps"] = "Collapse expanded",
        ["TipCollapseGaps"] = "Collapse all manually expanded gaps",
        ["LblWrap"] = "Wrap:",
        ["TipWrap"] = "Long line wrapping mode (Word Wrap)",
        ["WrapOff"] = "Off",
        ["WrapFit"] = "Fit width",
        ["WrapChars"] = "By chars",
        ["TipWrapChars"] = "Max characters per line (40–500)",
        ["TipLangToggle"] = "Switch UI language (EN / RU)",

        // Search bar
        ["LblSearch"] = "🔍 Search:",
        ["TipRegex"] = "Regular expression (Regex)",
        ["TipCase"] = "Match case",
        ["BtnMatchesOnly"] = "Matches only",
        ["TipMatchesOnly"] = "Hide non-matching lines (with GitHub-style neighbor line expanders)",
        ["TipPrevHit"] = "Previous match (Shift+F3)",
        ["TipNextHit"] = "Next match (F3)",
        ["TipClearSearch"] = "Clear search",
        ["SearchZeroHits"] = "0 hits",

        // Sidebar
        ["BtnAll"] = "All",
        ["BtnNone"] = "None",
        ["BtnNoneShort"] = "None",
        ["BtnOnlyErrors"] = "Errors only",
        ["HdrSystem"] = "SYSTEM CATEGORIES (▸ NESTED)",
        ["HdrUncategorized"] = "UNMATCHED LINES",
        ["HdrCustom"] = "CUSTOM FILTERS",
        ["BtnAddCustom"] = "+ Add",
        ["HintEmptyCustom"] = "Click \"+ Add\" or \"+\" on any category to create a nested filter.",
        ["HdrMods"] = "MODS",
        ["TipModSearch"] = "Filter mod list...",
        ["TipExpand"] = "Expand / collapse nested filters",
        ["TipAddChild"] = "Add nested filter inside this category",
        ["TipSolo"] = "Show only this category / subfilter",
        ["TipEdit"] = "Edit",
        ["TipDelete"] = "Delete",

        // Context menu
        ["MenuCopy"] = "Copy selected lines (Ctrl+C)",
        ["MenuExpand5"] = "Show ±5 neighbor lines around this line",
        ["MenuExpand20"] = "Show ±20 neighbor lines around this line",
        ["MenuCreateFilter"] = "Create custom filter from this line / tag...",
        ["MenuCreateExclude"] = "Create exclude filter (hide similar)...",
        ["PrefixHide"] = "Hide: ",

        // Empty state & status
        ["EmptyTitle"] = "Drop an .rpt file here or click \"Open RPT\"",
        ["EmptySubtitle"] = "Automatically detects mod categories, multiline engine blocks, and nested tags.",
        ["StatusNoFile"] = "No file loaded",
        ["StatusFileLoaded"] = "{0}  ({1:F2} MB)  •  loaded in {2} ms",
        ["StatusStats"] = "Total: {0:N0}  |  Matched: {1:N0}  |  Context: {2:N0}  |  Hidden: {3:N0}  |  {4} ms",

        // Gap rows
        ["GapOne"] = "1 hidden line ({0})",
        ["GapMany"] = "{0} hidden lines ({1}–{2})",
        ["GapShowAll"] = "↕ Show all ({0})",
        ["TipGapDown"] = "Expand 10 lines down from the block above",
        ["TipGapAll"] = "Show all hidden lines in this gap",
        ["TipGapUp"] = "Expand 10 lines up from the block below",

        // System categories
        ["CatErrors"] = "Errors",
        ["CatErrorsSqf"] = "SQF / Scripts",
        ["CatErrorsOther"] = "Other errors",
        ["CatWarnings"] = "Warnings",
        ["CatEngine"] = "Engine / Configs",
        ["CatEngineConfig"] = "Configs / CfgPatches",
        ["CatEngineStrings"] = "Localization (Stringtable)",
        ["CatEngineAssets"] = "Models / Animations / Sound / Classes",
        ["CatStartup"] = "Startup & System",
        ["CatStartupHeader"] = "Header & DLC",
        ["CatStartupAddons"] = "Loaded Addons (PBO)",
        ["CatStartupMods"] = "List of Mods",
        ["CatStartupHardware"] = "Hardware (DX11 / Audio / Joystick)",
        ["CatStartupEmpty"] = "Empty lines / separators",
        ["CatUncategorized"] = "Uncategorized (other)",

        // Filter Editor Dialog
        ["DlgTitle"] = "Custom Filter",
        ["DlgParent"] = "Parent category (for nested filter)",
        ["DlgRootOption"] = "(Root filter — no parent)",
        ["DlgName"] = "Filter name",
        ["DlgPattern"] = "Pattern (substring or Regex)",
        ["DlgRegex"] = "Regular expression (Regex)",
        ["DlgIgnoreCase"] = "Ignore case",
        ["DlgExclude"] = "Exclude filter (hide matching lines)",
        ["DlgColor"] = "Badge color",
        ["DlgCancel"] = "Cancel",
        ["DlgSave"] = "Save",
        ["DlgMatchCat"] = "Matches in category: {0}",
        ["DlgMatchLog"] = "Matches in log: {0}",
        ["DlgRegexErr"] = "Regex error",
        ["DlgErrNoName"] = "Enter a filter name.",
        ["DlgErrNoPattern"] = "Enter a search pattern.",
        ["DlgErrBadRegex"] = "Invalid regular expression: {0}",
        ["PrefixSys"] = "[System] ",
        ["PrefixMod"] = "[Mod] ",
        ["PrefixCustom"] = "[Custom] ",

        // Dialogs / errors
        ["OpenDlgTitle"] = "Open Arma 3 Log (.rpt)",
        ["ErrOpenTitle"] = "Failed to open RPT",
        ["ErrOpenBody"] = "Could not open file:\n{0}",
        ["InfoNoRpt"] = "No .rpt files found in:\n{0}",
        ["ErrUnhandledTitle"] = "DD_LogViewer — Error",
        ["ErrUnhandledBody"] = "Unexpected error:\n{0}\n\n{1}"
    };
}
