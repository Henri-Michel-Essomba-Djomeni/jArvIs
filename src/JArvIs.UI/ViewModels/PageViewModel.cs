using CommunityToolkit.Mvvm.ComponentModel;

namespace JArvIs.UI.ViewModels;

public abstract class PageViewModel : ObservableObject
{
    protected PageViewModel(string title) => Title = title;
    public string Title { get; }
}

public sealed class PlaceholderPageViewModel : PageViewModel
{
    public PlaceholderPageViewModel(string title) : base(title) { }
}