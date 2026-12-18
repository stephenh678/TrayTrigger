using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace TrayTrigger.Tests;

/// <summary>
/// One rule for every button Smart Search reads on a page: what it does decides whether Enter presses it. A button that
/// only opens or reads something (a Windows tool, a web page, a check) runs; one that changes, deletes or starts
/// something is shown on its page. Its command's name says which, so a command that opens something is named Open….
/// </summary>
public class SmartSearchButtonRuleTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TrayTrigger.csproj"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("TrayTrigger.csproj");
    }

    [Theory]
    [InlineData("OpenTaskManagerCommand", "Task Manager", true)]
    [InlineData("OpenSteamGridDbSiteCommand", "Get Free Key", true)]
    [InlineData("SteamGridDbKeyCheck.CheckCommand", "Check the SteamGridDB API key", true)]
    [InlineData("DataContext.OpenAdvancedDisplaySettingsCommand", "Display Settings", true)]
    [InlineData("CopyStutterResultsCommand", "Copy Results", true)]
    [InlineData("ClearLogCommand", "Clear Log", false)]
    [InlineData("ResetSettingsCommand", "Reset to Defaults", false)]
    [InlineData("RunStutterCheckCommand", "Run Stutter Check", false)]
    [InlineData("TestDefaultPreLaunchScriptCommand", "Test", false)]
    [InlineData("OpenerlessCommand", "Restore...", false)]
    [InlineData(null, "Open Folder", true)]
    [InlineData(null, "Restore...", false)]
    public void WhatAButtonDoes_DecidesWhetherEnterPressesIt(string? command, string label, bool presses) =>
        Assert.Equal(presses, AskPageReader.OnlyOpens(command, label));

    /// <summary>A command that opens a page, a program or a web page is named after it, so Smart Search presses it on Enter.</summary>
    [Fact]
    public void ACommandThatOpensSomething_IsNamedOpen()
    {
        var opens = new Regex(@"\b([A-Z]\w*Command) = new (?:Async)?RelayCommand(?:<[^>]*>)?\([^;]*?(?:SafeLaunchProcess|ShellOpen\.Open|OpenUrl|Process\.Start)");
        var misnamed = Directory.GetFiles(Path.Combine(RepoRoot(), "ViewModels"), "*.cs", SearchOption.AllDirectories)
            .SelectMany(file => opens.Matches(File.ReadAllText(file)).Select(m => $"{Path.GetFileName(file)}: {m.Groups[1].Value}"))
            .Where(name => !AskPageReader.SafeVerbs.Any(v => name.Split(": ")[1].StartsWith(v, StringComparison.Ordinal)))
            .ToList();
        Assert.True(misnamed.Count == 0, "Opens something but isn't named Open...: " + string.Join(", ", misnamed));
    }

    [Fact]
    public void SmartSearch_PressesAButton_ByTheRule()
    {
        string ask = File.ReadAllText(Path.Combine(RepoRoot(), "MainWindow.Ask.cs"));
        Assert.Contains("bool safe = OnlyOpens(BindingOperations.GetBinding(button, ButtonBase.CommandProperty)", ask);
    }
}
