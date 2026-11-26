using CommunityToolkit.Mvvm.Input;
using M29.Contracts;

namespace M29.Client.ViewModels;

public enum JobTab { Overview, Offers, Files, FollowUp }

public interface IJobPage
{
    JobDto? Job { get; }
    JobTab Tab { get; }
    IRelayCommand<JobTab> ShowTabCommand { get; }
}
