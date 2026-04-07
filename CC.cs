// TODO:
//  ✅ Storage
//  ✅ Auto Complete
//  Edit

using System.Text;

var times = Storage.LoadTimes(DateTime.Now);

while (true)
{
    if (times.Count != 0)
    {
        Console.WriteLine("Today tasks:");
        var totalDuration = TimeSpan.FromSeconds(0);
        foreach (var timeGroup in times.GroupBy(t => t.Title))
        {
            var duration = TimeSpan.FromSeconds(timeGroup.Sum(t => t.Duration.TotalSeconds));
            totalDuration += duration;
            Console.WriteLine($"{timeGroup.Key.PadRight(40, '.')}{Math.Floor(duration.TotalHours):00}:{duration.Minutes:00}:{duration.Seconds:00}");
        }
        var savedForegroundColor = Console.ForegroundColor;
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"{"Total".PadRight(40, '.')}{Math.Floor(totalDuration.TotalHours):00}:{totalDuration.Minutes:00}:{totalDuration.Seconds:00}");
        Console.ForegroundColor = savedForegroundColor;
        Console.WriteLine("======");
    }

    var title = AutoComplete.GetTitle();

    var currentTime = new Time(title);
    times.Add(currentTime);
    Storage.SaveTimes(times);
    Console.CursorVisible = false;
    var counter = 0;

    while (true)
    {
        if (counter++ % 5 == 0) // for better rendering performance
        {
            var duration = currentTime.Duration;
            Console.CursorLeft = 0;
            Console.Write($"{title.PadRight(40, '.')}{Math.Floor(duration.TotalHours):00}:{duration.Minutes:00}:{duration.Seconds:00}");
        }

        if (Console.KeyAvailable)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Modifiers is ConsoleModifiers.Alt && key.Key is ConsoleKey.S)
            {
                currentTime.Stop();
                Storage.SaveTimes(times);

                Console.WriteLine("\n");
                Console.CursorVisible = true;
                break;
            }
        }

        await Task.Delay(200);
    }
}

internal class Time(string title)
{
    public string Title { get; } = title;
    public DateTime Start { private set; get; } = DateTime.Now;
    public DateTime? End { private set; get; }
    public TimeSpan Duration => (End ?? DateTime.Now) - Start;

    public Time(string title, DateTime start, DateTime? end)
        : this(title)
    {
        if (end is not null && end <= start)
        {
            throw new Exception("End should be after start");
        }

        Start = start;
        End = end;
    }

    public void Stop() => End = DateTime.Now;
}

internal static class Storage
{
    private const string DirectoryName = "data";
    private const char Separator = '^';

    static Storage()
    {
        if (!Directory.Exists(DirectoryName))
        {
            Directory.CreateDirectory(DirectoryName);
        }
    }

    private static string GetFilePath(DateTime day) => Path.Combine(DirectoryName, day.ToString("yyyyMMdd") + ".txt");

    public static void SaveTimes(List<Time> times)
    {
        var path = GetFilePath(DateTime.Now);
        File.WriteAllLines(path, times.Select(t => $"{t.Title}{Separator}{t.Start:yyyy/MM/dd HH:mm:ss zzz}{Separator}{t.End:yyyy/MM/dd HH:mm:ss zzz}"), Encoding.UTF8);
    }

    public static List<Time> LoadTimes(DateTime day)
    {
        var path = GetFilePath(day);
        if (!File.Exists(path))
        {
            return [];
        }

        var lines = File.ReadAllLines(path, Encoding.UTF8);
        var times = lines
            .Select(l => l.Split(Separator))
            .Select((s, ln) => s.Length < 2 ? throw new Exception($"Invalid syntax on line {ln + 1}") : (title: string.Join(Separator, s[..^2]), start: s[^2].Trim(), end: s[^1].Trim()))
            .Select(x => (x.title, start: DateTime.Parse(x.start), end: string.IsNullOrEmpty(x.end) ? (DateTime?)null : DateTime.Parse(x.end)))
            .Select(x => new Time(x.title, x.start, x.end))
            .ToList();

        return times;
    }
}

internal static class AutoComplete
{
    public static List<string>? theList = null;
    public const int ScanLength = 10;

    private static string? currentSuggestion = null;
    private static List<int>? suggestionInTheListIndex = null;
    private static int? suggestionIndex = null;
    private static int? lastSuggestionIndex = null;
    private static int typedBeforeSuggestionLength = 0;
    private static string typed = string.Empty;


    public static List<string> LoadFrequentTitles()
    {
        HashSet<string> titles = [];

        for (var i = 0; i <= ScanLength; i++)
        {
            var times = Storage.LoadTimes(DateTime.Now.AddDays(-i));

            var dayTitles = times
                .AsEnumerable().Reverse() // To have the last added item in front
                .Select(t => t.Title);

            foreach (var title in dayTitles)
            {
                titles.Add(title);
            }
        }

        return titles.ToList();
    }

    public static string GetTitle()
    {
        theList ??= LoadFrequentTitles();

        Console.Write("Title? ");

        typed = string.Empty;
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key is ConsoleKey.Enter && typed.Trim() is { Length: > 0 } titleNormalized)
            {
                Console.WriteLine();
                return titleNormalized;
            }
            if (key.Key is ConsoleKey.Tab)
            {
                if (key.Modifiers is ConsoleModifiers.Shift)
                {
                    if (suggestionInTheListIndex is null || suggestionIndex is null)
                    {
                        Beep();
                        continue;
                    }
                    if (suggestionIndex is 0 && (suggestionInTheListIndex[^1] != -1 || suggestionInTheListIndex.Count <= 2))
                    {
                        Beep();
                        continue;
                    }

                    suggestionIndex = suggestionIndex is 0 ? suggestionInTheListIndex.Count - 2 : (suggestionIndex.Value - 1);

                    var newSuggestion = theList[suggestionInTheListIndex[suggestionIndex.Value]];
                    RewriteAutoComplete(newSuggestion);
                }
                else if (typedBeforeSuggestionLength > 0)
                {
                    if (suggestionIndex is not null && suggestionIndex + 1 < suggestionInTheListIndex?.Count)
                    {
                        suggestionIndex = suggestionInTheListIndex[suggestionIndex.Value + 1] is -1 ? 0 : (suggestionIndex.Value + 1);

                        var matchedTitle = theList[suggestionInTheListIndex[suggestionIndex.Value]];
                        RewriteAutoComplete(matchedTitle);
                    }
                    else
                    {
                        var (matchedTitle, matchedIndex) = Search(theList, typed[..typedBeforeSuggestionLength], lastSuggestionIndex ?? throw new NullReferenceException("lastMatchedFrequentTitleIndex should has value when typedTitleBeforeAutoCompleteLength has value"));
                        if (matchedTitle is null)
                        {
                            if (suggestionInTheListIndex is null)
                            {
                                suggestionInTheListIndex = [lastSuggestionIndex.Value, -1];
                                suggestionIndex = 0;
                                Beep();
                            }
                            else
                            {
                                suggestionInTheListIndex.Add(-1);
                                suggestionIndex = 0;
                                RewriteAutoComplete(theList[suggestionInTheListIndex[0]]);
                            }

                            continue;
                        }

                        RewriteAutoComplete(matchedTitle);

                        if (suggestionInTheListIndex is null)
                        {
                            suggestionInTheListIndex = [lastSuggestionIndex.Value, matchedIndex];
                            suggestionIndex = 1;
                        }
                        else
                        {
                            suggestionInTheListIndex.Add(matchedIndex);
                            suggestionIndex++;
                        }
                        lastSuggestionIndex = matchedIndex;
                    }
                }
                else if (currentSuggestion != null)
                {
                    Console.Write(currentSuggestion[typed.Length..]);
                    typedBeforeSuggestionLength = typed.Length;
                    typed = currentSuggestion;
                    suggestionIndex = null;
                    suggestionInTheListIndex = null;
                }
                else
                {
                    Beep();
                }

                continue;
            }
            else
            {
                typedBeforeSuggestionLength = 0;
            }

            if (key.Key is ConsoleKey.Backspace && typed.Length > 0)
            {
                typed = typed[..^1];
                Console.CursorLeft--;
                if (currentSuggestion is null || currentSuggestion.Length <= typed.Length)
                {
                    Console.Write(' ');
                }
                else
                {
                    var savedForegroundColor = Console.ForegroundColor;
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    Console.Write(currentSuggestion[typed.Length]);
                    Console.ForegroundColor = savedForegroundColor;
                }
                Console.CursorLeft--;
            }
            else if (char.IsLetter(key.KeyChar))
            {
                typed += key.KeyChar;
                Console.Write(key.KeyChar);
            }

            var frequentTitleMatched = false;

            if (typed.Length > 0)
            {
                var (matchedTitle, matchedIndex) = Search(theList, typed);
                if (matchedTitle is not null)
                {
                    lastSuggestionIndex = matchedIndex;
                    if (currentSuggestion != matchedTitle)
                    {
                        currentSuggestion = matchedTitle;
                        var savedForegroundColor = Console.ForegroundColor;
                        Console.ForegroundColor = ConsoleColor.DarkGray;
                        Console.CursorVisible = false;
                        var savedCursorLeft = Console.CursorLeft;
                        Console.Write(matchedTitle[typed.Length..]);
                        Console.CursorLeft = savedCursorLeft;
                        Console.ForegroundColor = savedForegroundColor;
                        Console.CursorVisible = true;
                    }

                    frequentTitleMatched = true;
                }
            }
            if (!frequentTitleMatched && currentSuggestion != null)
            {
                if (currentSuggestion.Length > typed.Length)
                {
                    var cleaner = new string(' ', currentSuggestion.Length - typed.Length);
                    Console.CursorVisible = false;
                    Console.Write(cleaner);
                    Console.CursorLeft -= cleaner.Length;
                    Console.CursorVisible = true;
                }
                currentSuggestion = null;
                lastSuggestionIndex = null;
            }
        }
    }

    private static (string? matchedTitle, int matchedIndex) Search(List<string> list, string target, int fromIndex = -1) => list
        .Skip(fromIndex + 1)
        .Select((t, i) => (t, i + fromIndex + 1))
        .FirstOrDefault(x => x.t.StartsWith(target, StringComparison.CurrentCultureIgnoreCase) && x.t.Length != target.Length);

    private static void RewriteAutoComplete(string newSuggestion)
    {
        if (currentSuggestion is null)
        {
            throw new NullReferenceException(nameof(currentSuggestion));
        }

        var diff = string.Empty;
        var cleanerLength = 0;
        for (var i = typedBeforeSuggestionLength; i < currentSuggestion.Length; i++)
        {
            if (i < newSuggestion.Length)
            {
                diff += newSuggestion[i];
            }
            else
            {
                diff += ' ';
                cleanerLength++;
            }
        }
        if (newSuggestion.Length > currentSuggestion.Length)
        {
            diff += newSuggestion[currentSuggestion.Length..];
        }

        Console.CursorVisible = false;
        Console.CursorLeft -= currentSuggestion.Length - typedBeforeSuggestionLength;
        Console.Write(diff);
        Console.CursorLeft -= cleanerLength;
        Console.CursorVisible = true;

        typed = currentSuggestion = newSuggestion;
    }

    private static void Beep()
    {
        if (OperatingSystem.IsWindows())
        {
            Console.Beep(350, 250);
        }
    }
}