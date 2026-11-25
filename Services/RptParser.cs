using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using DD_LogViewer.Models;

namespace DD_LogViewer.Services;

public sealed class ParsedRptResult
{
    public string FilePath { get; init; } = string.Empty;
    public long FileSizeBytes { get; init; }
    public List<LogLine> Lines { get; init; } = new();
    public Dictionary<string, int> DiscoveredModTags { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, Dictionary<string, int>> DiscoveredModSubTags { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

public static class RptParser
{
    // Matches Arma 3 RPT timestamps like " 3:17:12 " or "14:05:22.123 "
    private static readonly Regex TimestampRegex = new(
        @"^\s*(\d{1,2}:\d{2}:\d{2}(?:\.\d+)?)\s?(.*)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Matches bracketed mod tags + optional subtag:
    // e.g. [CBA] (xeh) ..., [DD_DCO] (Debug) ..., "[KP RANKS] (SERVER) ..., [ACE] [medical] ...
    private static readonly Regex BracketTagWithSubRegex = new(
        @"^""?\[([A-Za-z][A-Za-z0-9_.\- ]{0,27})\](?:\s*(?:\(([A-Za-z0-9_.\- ]{1,28})\)|\[([A-Za-z][A-Za-z0-9_.\- ]{0,27})\]))?",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Matches known unbracketed mod prefixes at start of message
    private static readonly Regex KnownModPrefixRegex = new(
        @"^""?(DD_[A-Za-z0-9_]+|Intercept|CBA|ACEAX|ACE|ACM|ACRE2?|TFAR|CUP|RHS(?:_[A-Za-z0-9]+)?|SFSM|SQFSM|DCO|LAMBS|ZEN|VCOM|ALiVE|OPEX|GRAD|KPLIB|Deformer)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Joystick axis line: "    0 ... X Axis [1,30]"
    private static readonly Regex JoystickAxisRegex = new(
        @"^\s+\d+\s+\.\.\.\s+",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Loaded addon PBO line: "dta\bin.pbo - 154089" or "F:\...\addons\foo.pbo - unknown"
    private static readonly Regex PboLineRegex = new(
        @"\.pbo\s+-\s+",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly HashSet<string> IgnoredBracketTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "true", "false", "null", "any", "objNull", "grpNull", "scalar", "string", "array", "code", "object",
        "INFO", "DEBUG", "TRACE", "WARN", "WARNING", "ERROR", "FATAL", "RPT", "LOG"
    };

    private enum ParserSection
    {
        None,
        HeaderAndDlc,
        LoadedAddons,
        ModsList,
        JoystickAxes
    }

    public static ParsedRptResult ParseFile(string filePath)
    {
        var lines = new List<LogLine>(8192);
        var modCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var subTagCounts = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);

        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        long fileSize = fs.Length;
        using var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 65536);

        string? raw;
        int index = 0;
        var section = ParserSection.HeaderAndDlc;
        bool inErrorBlock = false;
        LogLine? prevNonEmpty = null;

        while ((raw = reader.ReadLine()) is not null)
        {
            string timestamp = string.Empty;
            string message = raw;
            bool hasTimestamp = false;

            var tsMatch = TimestampRegex.Match(raw);
            if (tsMatch.Success)
            {
                hasTimestamp = true;
                timestamp = tsMatch.Groups[1].Value;
                message = tsMatch.Groups[2].Value;
            }

            var trimmed = message.Trim();

            // 1. Empty / separator line
            if (trimmed.Length == 0)
            {
                // Empty line ends joystick axis block, but NOT LoadedAddons/ModsList right after header
                if (section == ParserSection.JoystickAxes)
                    section = ParserSection.None;

                lines.Add(new LogLine
                {
                    Index = index++,
                    Timestamp = timestamp,
                    RawText = raw,
                    Message = message,
                    Severity = LogSeverity.System,
                    BlockKind = RptBlockKind.EmptySeparator
                });
                continue;
            }

            // 2. Check explicit Arma 3 multiline section boundaries
            var blockKind = DetectSectionAndBlockKind(trimmed, message, hasTimestamp, ref section);

            // 3. Check if this is a multiline continuation line ("➥ Context:", indented error continuation, etc.)
            bool isContinuation = false;
            LogSeverity severity = LogSeverity.Normal;
            string? modTag = null;
            string? subTag = null;

            if (blockKind != RptBlockKind.None)
            {
                inErrorBlock = false;
                severity = LogSeverity.System;
            }
            else if (trimmed.StartsWith("➥", StringComparison.Ordinal) ||
                     trimmed.StartsWith("Context:", StringComparison.OrdinalIgnoreCase))
            {
                isContinuation = true;
                if (prevNonEmpty is not null)
                {
                    severity = prevNonEmpty.Severity;
                    modTag = prevNonEmpty.DetectedModTag;
                    subTag = prevNonEmpty.DetectedSubTag;
                    blockKind = prevNonEmpty.BlockKind;
                }
            }
            else
            {
                severity = DetectSeverity(trimmed, hasTimestamp, message, ref inErrorBlock, out bool isErrorContinuation);
                if (isErrorContinuation)
                {
                    isContinuation = true;
                    if (prevNonEmpty is not null && prevNonEmpty.DetectedModTag is not null)
                    {
                        modTag = prevNonEmpty.DetectedModTag;
                        subTag = prevNonEmpty.DetectedSubTag;
                    }
                }
                else
                {
                    (modTag, subTag) = DetectModAndSubTag(trimmed);

                    // Non-timestamped indented continuation of previous mod/system line (multiline diag_log)
                    if (modTag is null && !hasTimestamp && (raw.StartsWith(' ') || raw.StartsWith('\t')) && prevNonEmpty is not null)
                    {
                        isContinuation = true;
                        modTag = prevNonEmpty.DetectedModTag;
                        subTag = prevNonEmpty.DetectedSubTag;
                        severity = prevNonEmpty.Severity;
                        blockKind = prevNonEmpty.BlockKind;
                    }
                }
            }

            if (modTag is not null)
            {
                modCounts.TryGetValue(modTag, out int c);
                modCounts[modTag] = c + 1;

                if (subTag is not null)
                {
                    if (!subTagCounts.TryGetValue(modTag, out var subs))
                    {
                        subs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                        subTagCounts[modTag] = subs;
                    }
                    subs.TryGetValue(subTag, out int sc);
                    subs[subTag] = sc + 1;
                }
            }

            var line = new LogLine
            {
                Index = index++,
                Timestamp = timestamp,
                RawText = raw,
                Message = message,
                DetectedModTag = modTag,
                DetectedSubTag = subTag,
                Severity = severity,
                BlockKind = blockKind,
                IsContinuation = isContinuation
            };

            lines.Add(line);
            prevNonEmpty = line;
        }

        return new ParsedRptResult
        {
            FilePath = filePath,
            FileSizeBytes = fileSize,
            Lines = lines,
            DiscoveredModTags = modCounts,
            DiscoveredModSubTags = subTagCounts
        };
    }

    private static RptBlockKind DetectSectionAndBlockKind(
        string trimmed,
        string message,
        bool hasTimestamp,
        ref ParserSection section)
    {
        // Explicit section headers
        if (trimmed.Contains("==== Loaded addons ====", StringComparison.OrdinalIgnoreCase))
        {
            section = ParserSection.LoadedAddons;
            return RptBlockKind.LoadedAddons;
        }

        if (trimmed.Contains("List of mods", StringComparison.OrdinalIgnoreCase) && trimmed.StartsWith("===", StringComparison.Ordinal))
        {
            section = ParserSection.ModsList;
            return RptBlockKind.ModsList;
        }

        if (trimmed.StartsWith("----", StringComparison.Ordinal) &&
            (trimmed.Contains("Game", StringComparison.OrdinalIgnoreCase) ||
             trimmed.Contains("Dlcs", StringComparison.OrdinalIgnoreCase) ||
             trimmed.Contains("Mods", StringComparison.OrdinalIgnoreCase)))
        {
            section = ParserSection.HeaderAndDlc;
            return RptBlockKind.HeaderAndDlc;
        }

        if (trimmed.StartsWith("Detected Joystick:", StringComparison.OrdinalIgnoreCase))
        {
            section = ParserSection.JoystickAxes;
            return RptBlockKind.HardwareAndInit;
        }

        // Single-line hardware / init / startup engine entries
        if (trimmed.StartsWith("DX11 -", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Selected Audio Output:", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("InitSound", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Initializing stats manager", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Starting initial content check", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Steam Manager initialized", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Steam beta branch:", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Detected number of DLCs:", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Allocator:", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("PhysMem:", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("CPU:", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("OS:", StringComparison.OrdinalIgnoreCase))
        {
            if (section is ParserSection.ModsList or ParserSection.LoadedAddons)
                section = ParserSection.None;
            return RptBlockKind.HardwareAndInit;
        }

        // Handle active multiline sections
        if (section == ParserSection.JoystickAxes)
        {
            if (JoystickAxisRegex.IsMatch(message))
                return RptBlockKind.HardwareAndInit;
            section = ParserSection.None;
        }

        if (section == ParserSection.LoadedAddons)
        {
            if (PboLineRegex.IsMatch(trimmed))
                return RptBlockKind.LoadedAddons;
            if (trimmed.StartsWith("=====", StringComparison.Ordinal))
            {
                section = ParserSection.None;
                return RptBlockKind.LoadedAddons;
            }
            section = ParserSection.None;
        }

        if (section == ParserSection.ModsList)
        {
            if (trimmed.StartsWith("=====", StringComparison.Ordinal))
            {
                section = ParserSection.None;
                return RptBlockKind.ModsList;
            }

            // Inside List of mods table: metadata lines or pipe-delimited rows or indented rows
            if (trimmed.StartsWith("modsReadOnly", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("safeModsActivated", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("customMods", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("hash", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("----", StringComparison.Ordinal) ||
                trimmed.Contains('|'))
            {
                return RptBlockKind.ModsList;
            }

            section = ParserSection.None;
        }

        if (section == ParserSection.HeaderAndDlc)
        {
            if (!hasTimestamp && (
                    trimmed.StartsWith("===", StringComparison.Ordinal) ||
                    trimmed.StartsWith("==", StringComparison.Ordinal) ||
                    trimmed.StartsWith("Original output", StringComparison.OrdinalIgnoreCase) ||
                    trimmed.StartsWith("Exe timestamp", StringComparison.OrdinalIgnoreCase) ||
                    trimmed.StartsWith("Current time", StringComparison.OrdinalIgnoreCase) ||
                    trimmed.StartsWith("Type:", StringComparison.OrdinalIgnoreCase) ||
                    trimmed.StartsWith("Build:", StringComparison.OrdinalIgnoreCase) ||
                    trimmed.StartsWith("Version:", StringComparison.OrdinalIgnoreCase)))
            {
                return RptBlockKind.HeaderAndDlc;
            }

            // DLC / Game table rows have leading spaces after timestamp and yes/no columns
            if (hasTimestamp && (
                    trimmed.StartsWith("name ", StringComparison.OrdinalIgnoreCase) ||
                    trimmed.StartsWith("index ", StringComparison.OrdinalIgnoreCase) ||
                    trimmed.StartsWith("----", StringComparison.Ordinal) ||
                    (message.StartsWith("  ", StringComparison.Ordinal) &&
                     (trimmed.Contains(" yes ", StringComparison.Ordinal) ||
                      trimmed.Contains(" no ", StringComparison.Ordinal)))))
            {
                return RptBlockKind.HeaderAndDlc;
            }

            section = ParserSection.None;
        }

        // Stray PBO lines or horizontal rules outside sections
        if (PboLineRegex.IsMatch(trimmed))
            return RptBlockKind.LoadedAddons;

        if (trimmed.Length >= 10 && trimmed.All(c => c == '=' || c == '-'))
            return RptBlockKind.HeaderAndDlc;

        return RptBlockKind.None;
    }

    private static LogSeverity DetectSeverity(
        string trimmed,
        bool hasTimestamp,
        string message,
        ref bool inErrorBlock,
        out bool isErrorContinuation)
    {
        isErrorContinuation = false;

        if (trimmed.StartsWith("Error", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Generic error", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Undefined variable", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Scripting function", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Assert", StringComparison.OrdinalIgnoreCase))
        {
            inErrorBlock = true;
            return LogSeverity.Error;
        }

        if (inErrorBlock && (
                trimmed.StartsWith("File ", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("...", StringComparison.Ordinal) ||
                trimmed.StartsWith("|#|", StringComparison.Ordinal) ||
                (!hasTimestamp && (message.StartsWith(' ') || message.StartsWith('\t')))))
        {
            isErrorContinuation = true;
            return LogSeverity.Error;
        }

        inErrorBlock = false;

        if (trimmed.StartsWith("Warning", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Attempt to override", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Conflicting addon", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Unsupported language", StringComparison.OrdinalIgnoreCase))
        {
            return LogSeverity.Warning;
        }

        if (trimmed.StartsWith("Updating base class", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Skipped loading of addon", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Config '", StringComparison.OrdinalIgnoreCase))
        {
            return LogSeverity.System;
        }

        return LogSeverity.Normal;
    }

    private static (string? ModTag, string? SubTag) DetectModAndSubTag(string trimmed)
    {
        if (trimmed.Length < 3)
            return (null, null);

        var bracketMatch = BracketTagWithSubRegex.Match(trimmed);
        if (bracketMatch.Success)
        {
            var tag = bracketMatch.Groups[1].Value.Trim();
            if (tag.Length >= 2 && !IgnoredBracketTokens.Contains(tag) && !tag.Contains(','))
            {
                var sub = bracketMatch.Groups[2].Success
                    ? bracketMatch.Groups[2].Value.Trim()
                    : (bracketMatch.Groups[3].Success ? bracketMatch.Groups[3].Value.Trim() : null);

                if (!string.IsNullOrEmpty(sub) && (IgnoredBracketTokens.Contains(sub) || sub.Contains(',')))
                    sub = null;

                return (tag, sub);
            }
        }

        var prefixMatch = KnownModPrefixRegex.Match(trimmed);
        if (prefixMatch.Success)
        {
            var tag = prefixMatch.Groups[1].Value;
            int afterIdx = prefixMatch.Length;
            if (afterIdx >= trimmed.Length ||
                trimmed[afterIdx] is ' ' or ':' or ']' or '-' or '(' or '_')
            {
                string? sub = null;
                if (tag.Equals("Intercept", StringComparison.OrdinalIgnoreCase))
                {
                    if (trimmed.Contains("Invoker", StringComparison.OrdinalIgnoreCase)) sub = "Invoker";
                    else if (trimmed.Contains("Plugin", StringComparison.OrdinalIgnoreCase)) sub = "Plugin";
                    else if (trimmed.Contains("Pre-Init", StringComparison.OrdinalIgnoreCase)) sub = "Pre-Init";
                }
                return (tag, sub);
            }
        }

        return (null, null);
    }
}
