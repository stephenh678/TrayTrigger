using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Input;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Views;

public partial class GameCandidatePickerDialog : Window
{
    public GameCandidate? SelectedCandidate { get; private set; }

    public GameCandidatePickerDialog(string folderPath, List<GameCandidate> candidates)
    {
        InitializeComponent();
        WindowThemeService.PrepareForFirstShow(this);

        Owner = WindowHelper.ActiveOwner();

        Loaded += (s, e) =>
        {
            WindowThemeService.CenterOverOwner(this);
            Activate();
        };

        string folderName = Path.GetFileName(folderPath.TrimEnd('\\', '/'));
        SubtitleTextBlock.Text = candidates.Count == 1
            ? "Found 1 executable in this folder. Confirm it is the game:"
            : $"Found {candidates.Count} executables in this folder. Pick the one that starts the game:";

        var items = new List<CandidatePickerItem>();
        for (int i = 0; i < candidates.Count; i++)
        {
            var c = candidates[i];
            bool isRec = (i == 0 && c.ConfidenceScore >= 50);
            items.Add(new CandidatePickerItem(c, isRec));
        }

        CandidatesListBox.ItemsSource = items;
        if (items.Count > 0)
        {
            CandidatesListBox.SelectedIndex = 0;
        }
    }

    private void AddButton_Click(object sender, RoutedEventArgs e)
    {
        ConfirmSelection();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void CandidatesListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        ConfirmSelection();
    }

    private void ConfirmSelection()
    {
        if (CandidatesListBox.SelectedItem is CandidatePickerItem item)
        {
            SelectedCandidate = item.Candidate;
            DialogResult = true;
            Close();
        }
    }
}
