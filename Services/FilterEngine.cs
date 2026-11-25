using System.Text.RegularExpressions;
using DD_LogViewer.Models;

namespace DD_LogViewer.Services;

public sealed class FilterEngine
{
    public const string SystemErrorsId = "sys_errors";
    public const string SystemErrorsSqfId = "sys_errors_sqf";
    public const string SystemErrorsOtherId = "sys_errors_other";

    public const string SystemWarningsId = "sys_warnings";

    public const string SystemEngineId = "sys_engine";
    public const string SystemEngineConfigId = "sys_engine_config";
    public const string SystemEngineStringsId = "sys_engine_strings";
    public const string SystemEngineAssetsId = "sys_engine_assets";

    public const string SystemStartupId = "sys_startup";
    public const string SystemStartupHeaderId = "sys_startup_header";
    public const string SystemStartupAddonsId = "sys_startup_addons";
    public const string SystemStartupModsId = "sys_startup_mods";
    public const string SystemStartupHardwareId = "sys_startup_hardware";
    public const string SystemStartupEmptyId = "sys_startup_empty";

    public const string UncategorizedId = "sys_uncategorized";

    private static readonly string[] ModPalette =
    {
        "#58A6FF", "#3FB950", "#D2A8FF", "#79C0FF",
        "#FFA657", "#56D364", "#FF7B72", "#E3B341",
        "#A5D6FF", "#F778BA", "#39C5CF", "#C9D1D9"
    };

    public static List<FilterRule> CreateDefaultSystemFilters()
    {
        // 1. Errors (with nested SQF & Other)
        var errors = new FilterRule
        {
            Id = SystemErrorsId,
            Name = "Ошибки (Errors)",
            Group = FilterGroup.System,
            Pattern = @"^\s*(?:\d{1,2}:\d{2}:\d{2}(?:\.\d+)?\s+)?(?:Error\b|Generic error|Undefined variable|Scripting function|Assert\b|File .+, line \d+|\|\#\|)",
            IsRegex = true,
            IgnoreCase = true,
            ColorHex = "#F85149",
            IsEnabled = true
        };
        errors.Children.Add(new FilterRule
        {
            Id = SystemErrorsSqfId,
            ParentId = SystemErrorsId,
            Name = "SQF / Скрипты",
            Group = FilterGroup.System,
            Pattern = @"Error in expression|Error position:|Undefined variable|Generic error|Scripting function|File .+, line \d+|\|\#\|",
            IsRegex = true,
            IgnoreCase = true,
            ColorHex = "#FF7B72",
            IsEnabled = true
        });
        errors.Children.Add(new FilterRule
        {
            Id = SystemErrorsOtherId,
            ParentId = SystemErrorsId,
            Name = "Прочие ошибки",
            Group = FilterGroup.System,
            Pattern = @"^\s*(?:\d{1,2}:\d{2}:\d{2}(?:\.\d+)?\s+)?(?:Error\b|Assert\b)",
            IsRegex = true,
            IgnoreCase = true,
            ColorHex = "#F85149",
            IsEnabled = true
        });

        // 2. Warnings
        var warnings = new FilterRule
        {
            Id = SystemWarningsId,
            Name = "Предупреждения (Warnings)",
            Group = FilterGroup.System,
            Pattern = @"^\s*(?:\d{1,2}:\d{2}:\d{2}(?:\.\d+)?\s+)?(?:Warning\b|Attempt to override|Conflicting addon|Unsupported language)",
            IsRegex = true,
            IgnoreCase = true,
            ColorHex = "#D29922",
            IsEnabled = true
        };

        // 3. Engine / Configs (with nested subcategories)
        var engine = new FilterRule
        {
            Id = SystemEngineId,
            Name = "Движок / Конфиги (Engine)",
            Group = FilterGroup.System,
            Pattern = @"^\s*(?:\d{1,2}:\d{2}:\d{2}(?:\.\d+)?\s+)?(?:Updating base class|Skipped loading of addon|Config '.+' contains a duplicate|Cannot evaluate 'Read|bin\\config\.bin/|Item str_|String STR_|Unsupported language|Animation\b|Sound:|No entry|Cannot load|Missing\b|Deinitialized shape|LODShape|Ragdoll|PhysX|Class .+ destroyed|Unable to retrieve)",
            IsRegex = true,
            IgnoreCase = true,
            ColorHex = "#8B949E",
            IsEnabled = true
        };
        engine.Children.Add(new FilterRule
        {
            Id = SystemEngineConfigId,
            ParentId = SystemEngineId,
            Name = "Конфиги / CfgPatches",
            Group = FilterGroup.System,
            Pattern = @"Updating base class|Skipped loading of addon|contains a duplicate CfgPatches|Cannot evaluate 'Read|bin\\config\.bin/",
            IsRegex = true,
            IgnoreCase = true,
            ColorHex = "#8B949E",
            IsEnabled = true
        });
        engine.Children.Add(new FilterRule
        {
            Id = SystemEngineStringsId,
            ParentId = SystemEngineId,
            Name = "Локализация (Stringtable)",
            Group = FilterGroup.System,
            Pattern = @"Item str_|String STR_|stringtable\.(xml|csv)|Unsupported language",
            IsRegex = true,
            IgnoreCase = true,
            ColorHex = "#A5D6FF",
            IsEnabled = true
        });
        engine.Children.Add(new FilterRule
        {
            Id = SystemEngineAssetsId,
            ParentId = SystemEngineId,
            Name = "Модели / Анимации / Звук / Классы",
            Group = FilterGroup.System,
            Pattern = @"Animation\b|Sound:|No entry|Cannot load|Missing\b|Deinitialized shape|LODShape|Ragdoll|PhysX|Class .+ destroyed|Unable to retrieve",
            IsRegex = true,
            IgnoreCase = true,
            ColorHex = "#7D8590",
            IsEnabled = true
        });

        // 4. Startup / System blocks (disabled by default to reduce noise)
        var startup = new FilterRule
        {
            Id = SystemStartupId,
            Name = "Запуск и система (Startup)",
            Group = FilterGroup.System,
            Pattern = string.Empty,
            ColorHex = "#6E7681",
            IsEnabled = false
        };
        startup.Children.Add(new FilterRule
        {
            Id = SystemStartupHeaderId,
            ParentId = SystemStartupId,
            Name = "Шапка и DLC",
            Group = FilterGroup.System,
            BlockKindFilter = RptBlockKind.HeaderAndDlc,
            ColorHex = "#6E7681",
            IsEnabled = false
        });
        startup.Children.Add(new FilterRule
        {
            Id = SystemStartupAddonsId,
            ParentId = SystemStartupId,
            Name = "Loaded Addons (PBO)",
            Group = FilterGroup.System,
            BlockKindFilter = RptBlockKind.LoadedAddons,
            ColorHex = "#6E7681",
            IsEnabled = false
        });
        startup.Children.Add(new FilterRule
        {
            Id = SystemStartupModsId,
            ParentId = SystemStartupId,
            Name = "List of Mods",
            Group = FilterGroup.System,
            BlockKindFilter = RptBlockKind.ModsList,
            ColorHex = "#6E7681",
            IsEnabled = false
        });
        startup.Children.Add(new FilterRule
        {
            Id = SystemStartupHardwareId,
            ParentId = SystemStartupId,
            Name = "Оборудование (DX11 / Audio / Joystick)",
            Group = FilterGroup.System,
            BlockKindFilter = RptBlockKind.HardwareAndInit,
            ColorHex = "#6E7681",
            IsEnabled = false
        });
        startup.Children.Add(new FilterRule
        {
            Id = SystemStartupEmptyId,
            ParentId = SystemStartupId,
            Name = "Пустые строки / разделители",
            Group = FilterGroup.System,
            BlockKindFilter = RptBlockKind.EmptySeparator,
            ColorHex = "#484F58",
            IsEnabled = false
        });

        return [errors, warnings, engine, startup];
    }

    public static FilterRule CreateUncategorizedFilter() => new()
    {
        Id = UncategorizedId,
        Name = Loc.T("CatUncategorized"),
        Group = FilterGroup.Uncategorized,
        Pattern = string.Empty,
        ColorHex = "#A371F7",
        IsEnabled = true
    };

    public static void UpdateLocalizedNames(IEnumerable<FilterRule> systemRoots, FilterRule uncategorizedFilter)
    {
        uncategorizedFilter.Name = Loc.T("CatUncategorized");

        foreach (var r in systemRoots.SelectMany(x => x.EnumerateSelfAndDescendants()))
        {
            if (r.Group != FilterGroup.System) continue;
            r.Name = r.Id switch
            {
                SystemErrorsId => Loc.T("CatErrors"),
                SystemErrorsSqfId => Loc.T("CatErrorsSqf"),
                SystemErrorsOtherId => Loc.T("CatErrorsOther"),
                SystemWarningsId => Loc.T("CatWarnings"),
                SystemEngineId => Loc.T("CatEngine"),
                SystemEngineConfigId => Loc.T("CatEngineConfig"),
                SystemEngineStringsId => Loc.T("CatEngineStrings"),
                SystemEngineAssetsId => Loc.T("CatEngineAssets"),
                SystemStartupId => Loc.T("CatStartup"),
                SystemStartupHeaderId => Loc.T("CatStartupHeader"),
                SystemStartupAddonsId => Loc.T("CatStartupAddons"),
                SystemStartupModsId => Loc.T("CatStartupMods"),
                SystemStartupHardwareId => Loc.T("CatStartupHardware"),
                SystemStartupEmptyId => Loc.T("CatStartupEmpty"),
                _ => r.Name
            };
        }
    }

    public static List<FilterRule> BuildModFilters(
        Dictionary<string, int> discoveredModTags,
        Dictionary<string, Dictionary<string, int>> discoveredModSubTags)
    {
        var result = new List<FilterRule>();
        int colorIdx = 0;

        foreach (var kvp in discoveredModTags
                     .OrderByDescending(k => k.Value)
                     .ThenBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
        {
            string color = ModPalette[colorIdx % ModPalette.Length];
            colorIdx++;

            var modRule = new FilterRule
            {
                Id = $"mod_{kvp.Key.ToLowerInvariant()}",
                Name = $"[{kvp.Key}]",
                Group = FilterGroup.Mod,
                ModTagKey = kvp.Key,
                Pattern = kvp.Key,
                IsRegex = false,
                IgnoreCase = true,
                ColorHex = color,
                IsEnabled = true,
                MatchCount = kvp.Value
            };

            if (discoveredModSubTags.TryGetValue(kvp.Key, out var subs) && subs.Count > 0)
            {
                foreach (var subKvp in subs
                             .OrderByDescending(s => s.Value)
                             .ThenBy(s => s.Key, StringComparer.OrdinalIgnoreCase))
                {
                    modRule.Children.Add(new FilterRule
                    {
                        Id = $"{modRule.Id}__sub_{subKvp.Key.ToLowerInvariant()}",
                        ParentId = modRule.Id,
                        Name = $"({subKvp.Key})",
                        Group = FilterGroup.Mod,
                        ModTagKey = kvp.Key,
                        SubTagKey = subKvp.Key,
                        Pattern = $"[{kvp.Key}] ({subKvp.Key})",
                        IsRegex = false,
                        IgnoreCase = true,
                        ColorHex = color,
                        IsEnabled = true,
                        MatchCount = subKvp.Value
                    });
                }
            }

            result.Add(modRule);
        }

        return result;
    }

    /// <summary>
    /// Attaches custom nested filters (those with ParentId) into their parent's Children collection
    /// (supporting System, Mod, or Custom parents) and returns the top-level custom filters.
    /// </summary>
    public static List<FilterRule> AttachNestedCustomFilters(
        IEnumerable<FilterRule> systemRoots,
        IEnumerable<FilterRule> modRoots,
        IEnumerable<FilterRule> allCustomFilters)
    {
        // Remove previously attached custom children from all nodes
        var lookup = new Dictionary<string, FilterRule>(StringComparer.OrdinalIgnoreCase);

        void RegisterAndClean(FilterRule node)
        {
            for (int i = node.Children.Count - 1; i >= 0; i--)
            {
                if (node.Children[i].Group == FilterGroup.Custom)
                    node.Children.RemoveAt(i);
                else
                    RegisterAndClean(node.Children[i]);
            }
            lookup[node.Id] = node;
            node.NotifyChildrenChanged();
        }

        foreach (var sr in systemRoots) RegisterAndClean(sr);
        foreach (var mr in modRoots) RegisterAndClean(mr);

        var customList = allCustomFilters.ToList();
        foreach (var cf in customList)
        {
            cf.Children.Clear();
            lookup[cf.Id] = cf;
        }

        var topLevelCustom = new List<FilterRule>();
        foreach (var cf in customList)
        {
            if (!string.IsNullOrEmpty(cf.ParentId) &&
                !string.Equals(cf.ParentId, cf.Id, StringComparison.OrdinalIgnoreCase) &&
                lookup.TryGetValue(cf.ParentId, out var parent))
            {
                parent.Children.Add(cf);
                parent.NotifyChildrenChanged();
            }
            else
            {
                topLevelCustom.Add(cf);
            }
        }

        foreach (var cf in customList)
            cf.NotifyChildrenChanged();

        return topLevelCustom;
    }

    /// <summary>
    /// Classifies all log lines against the full filter tree (System, Mod, Custom, and their nested children),
    /// propagates multiline continuations, updates MatchCount everywhere, and marks Uncategorized lines.
    /// </summary>
    public static void ClassifyAll(
        IReadOnlyList<LogLine> lines,
        IReadOnlyList<FilterRule> systemRoots,
        IReadOnlyList<FilterRule> modRoots,
        IReadOnlyList<FilterRule> topLevelCustomRoots,
        FilterRule uncategorizedFilter)
    {
        var allRules = systemRoots
            .Concat(modRoots)
            .Concat(topLevelCustomRoots)
            .SelectMany(r => r.EnumerateSelfAndDescendants())
            .ToList();

        foreach (var f in allRules) f.MatchCount = 0;
        uncategorizedFilter.MatchCount = 0;

        var topCustomIncludes = topLevelCustomRoots.Where(f => !f.IsExclude).ToList();
        var allExcludes = allRules.Where(f => f.IsExclude).ToList();

        var modLookup = new Dictionary<string, FilterRule>(StringComparer.OrdinalIgnoreCase);
        foreach (var mf in modRoots)
        {
            if (!string.IsNullOrEmpty(mf.ModTagKey))
                modLookup[mf.ModTagKey] = mf;
        }

        // Map filterId -> FilterRule for quick continuation lookup
        var ruleById = allRules.ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);
        LogLine? prevNonEmpty = null;

        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            line.MatchedFilterIds.Clear();
            line.PrimaryBadge = string.Empty;
            line.PrimaryColorHex = "#8B949E";
            line.IsUncategorized = false;
            line.IsExcluded = false;

            // Check exclude rules
            for (int e = 0; e < allExcludes.Count; e++)
            {
                var ex = allExcludes[e];
                if (ex.MatchesOwnCondition(line))
                {
                    ex.MatchCount++;
                    if (ex.IsEnabled)
                        line.IsExcluded = true;
                }
            }

            // 1. Top-level Custom include filters (+ their nested children)
            for (int c = 0; c < topCustomIncludes.Count; c++)
                EvaluateNodeRecursive(line, topCustomIncludes[c], isRoot: true);

            // 2. Mod filters (O(1) lookup by DetectedModTag + nested subtags / custom children)
            if (line.DetectedModTag is not null && modLookup.TryGetValue(line.DetectedModTag, out var modFilter))
                EvaluateNodeRecursive(line, modFilter, isRoot: true);

            // 3. System filters (+ nested subcategories / custom children)
            for (int s = 0; s < systemRoots.Count; s++)
            {
                var sr = systemRoots[s];
                if (sr.Id == SystemStartupId)
                {
                    // Startup root matches if any of its block-kind children match
                    if (line.BlockKind != RptBlockKind.None)
                    {
                        RecordMatch(line, sr, "STARTUP");
                        for (int k = 0; k < sr.Children.Count; k++)
                            EvaluateNodeRecursive(line, sr.Children[k], isRoot: false);
                    }
                }
                else
                {
                    EvaluateNodeRecursive(line, sr, isRoot: true);
                }
            }

            // 4. Multiline continuation inheritance ("➥ Context:", error continuation, indented diag_log)
            if (line.IsContinuation && line.MatchedFilterIds.Count == 0 && prevNonEmpty is not null && !prevNonEmpty.IsUncategorized)
            {
                foreach (var inheritedId in prevNonEmpty.MatchedFilterIds)
                {
                    if (ruleById.TryGetValue(inheritedId, out var r))
                    {
                        r.MatchCount++;
                        line.MatchedFilterIds.Add(inheritedId);
                    }
                }
                line.PrimaryBadge = prevNonEmpty.PrimaryBadge;
                line.PrimaryColorHex = prevNonEmpty.PrimaryColorHex;
            }

            // 5. Uncategorized if matched NO include filter
            if (line.MatchedFilterIds.Count == 0)
            {
                line.IsUncategorized = true;
                line.MatchedFilterIds.Add(uncategorizedFilter.Id);
                line.PrimaryBadge = "OTHER";
                line.PrimaryColorHex = uncategorizedFilter.ColorHex;
                uncategorizedFilter.MatchCount++;
            }

            if (line.BlockKind != RptBlockKind.EmptySeparator)
                prevNonEmpty = line;
        }
    }

    private static bool EvaluateNodeRecursive(LogLine line, FilterRule node, bool isRoot)
    {
        if (node.IsExclude)
            return false;

        bool matched;
        if (node.Id == SystemErrorsId)
        {
            matched = line.Severity == LogSeverity.Error || node.MatchesOwnCondition(line);
        }
        else if (node.Id == SystemErrorsOtherId)
        {
            // "Other errors" only matches errors not already matched by SQF child
            matched = !line.MatchedFilterIds.Contains(SystemErrorsSqfId) &&
                      (line.Severity == LogSeverity.Error || node.MatchesOwnCondition(line));
        }
        else
        {
            matched = node.MatchesOwnCondition(line);
        }

        if (!matched)
            return false;

        string badge = GetBadgeForRule(node);
        RecordMatch(line, node, badge);

        for (int i = 0; i < node.Children.Count; i++)
        {
            var child = node.Children[i];
            if (child.IsExclude)
            {
                if (child.MatchesOwnCondition(line))
                {
                    child.MatchCount++;
                    if (child.IsEnabled)
                        line.IsExcluded = true;
                }
            }
            else
            {
                EvaluateNodeRecursive(line, child, isRoot: false);
            }
        }

        return true;
    }

    private static void RecordMatch(LogLine line, FilterRule rule, string badge)
    {
        if (!line.MatchedFilterIds.Contains(rule.Id))
        {
            rule.MatchCount++;
            line.MatchedFilterIds.Add(rule.Id);
        }

        // Prefer more specific child badge over its parent's badge if parent set the badge
        if (line.PrimaryBadge.Length == 0 || !string.IsNullOrEmpty(rule.ParentId))
        {
            if (line.PrimaryBadge.Length == 0 ||
                (rule.ParentId is not null && line.MatchedFilterIds.Contains(rule.ParentId) &&
                 rule.Group != FilterGroup.System))
            {
                line.PrimaryBadge = badge;
                line.PrimaryColorHex = rule.ColorHex;
            }
            else if (line.PrimaryBadge.Length == 0)
            {
                line.PrimaryBadge = badge;
                line.PrimaryColorHex = rule.ColorHex;
            }
        }
    }

    private static string GetBadgeForRule(FilterRule rule)
    {
        if (rule.Group == FilterGroup.Mod)
        {
            return !string.IsNullOrEmpty(rule.SubTagKey)
                ? $"{rule.ModTagKey}:{rule.SubTagKey}"
                : (rule.ModTagKey ?? rule.Name);
        }

        return rule.Id switch
        {
            SystemErrorsId or SystemErrorsOtherId => "ERROR",
            SystemErrorsSqfId => "SQF ERR",
            SystemWarningsId => "WARN",
            SystemEngineId => "ENGINE",
            SystemEngineConfigId => "CONFIG",
            SystemEngineStringsId => "STRING",
            SystemEngineAssetsId => "ASSET",
            SystemStartupId => "STARTUP",
            SystemStartupHeaderId => "HEADER",
            SystemStartupAddonsId => "PBO",
            SystemStartupModsId => "MODLIST",
            SystemStartupHardwareId => "HW/INIT",
            SystemStartupEmptyId => "EMPTY",
            _ => rule.Name
        };
    }

    /// <summary>
    /// Evaluates visible line indices respecting nested filter hierarchy:
    /// - If a parent is enabled, lines matching a DISABLED child (and no enabled child) are hidden.
    /// - If a parent is disabled, lines matching an ENABLED child are still shown.
    /// </summary>
    public static (List<int> MatchedIndices, HashSet<int> SearchHitIndices) EvaluateVisibleMatches(
        IReadOnlyList<LogLine> lines,
        IReadOnlyList<FilterRule> systemRoots,
        IReadOnlyList<FilterRule> modRoots,
        IReadOnlyList<FilterRule> topLevelCustomRoots,
        FilterRule uncategorizedFilter,
        string searchText,
        bool searchIsRegex,
        bool searchIgnoreCase,
        bool filterBySearch)
    {
        var allRoots = systemRoots
            .Concat(modRoots)
            .Concat(topLevelCustomRoots.Where(f => !f.IsExclude))
            .ToList();

        // Precompute enabled/disabled IDs and parent->include-children map for O(1) lookup per line
        var enabledIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var disabledChildIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var enabledChildIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void IndexRule(FilterRule r, bool isChild)
        {
            if (r.IsExclude) return;
            if (r.IsEnabled)
            {
                enabledIds.Add(r.Id);
                if (isChild) enabledChildIds.Add(r.Id);
            }
            else if (isChild)
            {
                disabledChildIds.Add(r.Id);
            }

            foreach (var c in r.Children)
                IndexRule(c, isChild: true);
        }

        foreach (var root in allRoots)
            IndexRule(root, isChild: false);

        if (uncategorizedFilter.IsEnabled)
            enabledIds.Add(uncategorizedFilter.Id);

        var matched = new List<int>(lines.Count / 4 + 64);
        var searchHits = new HashSet<int>();

        bool hasSearch = !string.IsNullOrWhiteSpace(searchText);
        Regex? searchRegex = null;
        if (hasSearch && searchIsRegex)
        {
            try
            {
                var opts = RegexOptions.Compiled | RegexOptions.CultureInvariant;
                if (searchIgnoreCase) opts |= RegexOptions.IgnoreCase;
                searchRegex = new Regex(searchText, opts, TimeSpan.FromMilliseconds(250));
            }
            catch
            {
                hasSearch = false;
            }
        }

        var comparison = searchIgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.IsExcluded)
                continue;

            bool hasEnabledRule = false;
            bool hasEnabledChild = false;
            bool hasDisabledChild = false;

            for (int k = 0; k < line.MatchedFilterIds.Count; k++)
            {
                var id = line.MatchedFilterIds[k];
                if (enabledIds.Contains(id))
                    hasEnabledRule = true;
                if (enabledChildIds.Contains(id))
                    hasEnabledChild = true;
                if (disabledChildIds.Contains(id))
                    hasDisabledChild = true;
            }

            // If line matched a disabled child and NO enabled child, hide it (so unchecking "(xeh)" hides CBA xeh spam!)
            bool passesFilter = hasEnabledChild || (hasEnabledRule && !hasDisabledChild);
            if (!passesFilter)
                continue;

            bool isSearchHit = false;
            if (hasSearch)
            {
                isSearchHit = searchRegex is not null
                    ? searchRegex.IsMatch(line.RawText)
                    : line.RawText.Contains(searchText, comparison);

                if (isSearchHit)
                    searchHits.Add(i);
            }

            if (filterBySearch && hasSearch && !isSearchHit)
                continue;

            matched.Add(i);
        }

        return (matched, searchHits);
    }
}
