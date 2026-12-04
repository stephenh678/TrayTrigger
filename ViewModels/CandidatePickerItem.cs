using System;
using System.Threading.Tasks;
using TrayTrigger.Services;

namespace TrayTrigger.ViewModels;

/// <summary>One executable offered in Choose Game Executable: the candidate, its icon (read in the background) and whether it is the recommended one.</summary>
public class CandidatePickerItem : ViewModelBase
{
    private System.Windows.Media.ImageSource? _iconImage;

    public GameCandidate Candidate { get; }
    public System.Windows.Media.ImageSource? IconImage
    {
        get => _iconImage;
        private set => SetProperty(ref _iconImage, value);
    }
    public string DisplaySize => Candidate.DisplaySize;
    public string DisplayPath => Candidate.DisplayPath;
    public bool IsRecommended { get; }

    public CandidatePickerItem(GameCandidate candidate, bool isRecommended = false)
    {
        Candidate = candidate;
        IsRecommended = isRecommended;

        Task.Run(() =>
        {
            try
            {
                var img = ExtractExeIcon(candidate.ExePath);
                if (img != null)
                {
                    System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
                    {
                        IconImage = img;
                    });
                }
            }
            catch (Exception ex)
            {
                LoggingService.Warn("ImportCoordinator", $"Failed to extract icon for '{candidate.ExePath}': {ex.Message}");
            }
        }).LogFailures("ImportCoordinator");
    }

    private static System.Windows.Media.ImageSource? ExtractExeIcon(string path)
    {
        return IconExtractorService.ExtractAssociatedBitmapSource(path);
    }
}
