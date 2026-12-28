using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace RokHud.Windows.Power;

public sealed record PowerPlanInfo(Guid Id, string Name, bool IsActive);

/// <summary>
/// Read-only discovery and allowlisted activation of Windows power schemes.
/// No arbitrary command text is accepted.
/// </summary>
public sealed class PowerPlanProvider
{
    private static readonly Regex GuidPattern = new(
        @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly IReadOnlyDictionary<Guid, string> KnownNames =
        new Dictionary<Guid, string>
        {
            [new Guid("381b4222-f694-41f0-9685-ff5bb260df2e")] = "Сбалансированная",
            [new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c")] = "Высокая производительность",
            [new Guid("a1841308-3541-4fab-bc81-f71556f20b4a")] = "Экономия энергии",
            [new Guid("e9a42b02-d5df-448d-aa00-03f14749eb61")] = "Максимальная производительность"
        };

    public IReadOnlyList<PowerPlanInfo> GetPowerPlans()
    {
        var output = RunPowerCfg("/list");
        var plans = new List<PowerPlanInfo>();

        foreach (var line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var match = GuidPattern.Match(line);
            if (!match.Success || !Guid.TryParse(match.Value, out var id))
                continue;

            var isActive = line.TrimEnd().EndsWith('*');
            var name = KnownNames.TryGetValue(id, out var knownName)
                ? knownName
                : $"Другой план ({id.ToString("D")[..8]})";

            plans.Add(new PowerPlanInfo(id, name, isActive));
        }

        if (plans.Count == 0)
            throw new InvalidOperationException("Windows не вернула список планов питания.");

        return plans
            .OrderByDescending(plan => plan.IsActive)
            .ThenBy(plan => plan.Name, StringComparer.CurrentCulture)
            .ToArray();
    }

    public PowerPlanInfo SetActive(Guid planId)
    {
        var availablePlan = GetPowerPlans()
            .FirstOrDefault(plan => plan.Id == planId);

        if (availablePlan is null)
            throw new InvalidOperationException("Выбранный план больше не доступен.");

        RunPowerCfg("/setactive", planId.ToString("D"));

        var activePlan = GetPowerPlans().FirstOrDefault(plan => plan.IsActive);
        if (activePlan is null || activePlan.Id != planId)
            throw new InvalidOperationException("Windows не подтвердила переключение плана питания.");

        return activePlan;
    }

    private static string RunPowerCfg(params string[] arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "powercfg.exe"),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = System.Text.Encoding.ASCII
        };

        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Не удалось запустить powercfg.exe.");

        var outputTask = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(10_000))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("powercfg.exe не завершился за отведённое время.");
        }

        var output = outputTask.GetAwaiter().GetResult();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"powercfg.exe завершился с кодом {process.ExitCode}.");

        return output;
    }
}
