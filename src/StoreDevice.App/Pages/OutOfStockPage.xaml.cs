using Microsoft.Extensions.DependencyInjection;
using StoreDevice.Client;
using StoreDevice.ViewModels;

namespace StoreDevice.App.Pages;

public partial class OutOfStockPage : ContentPage
{
    private readonly OutOfStockViewModel _vm;

    public OutOfStockPage()
        : this(Resolve<OutOfStockViewModel>())
    {
    }

    public OutOfStockPage(OutOfStockViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = _vm;
        PaintDuration();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        PaintDuration();
        await _vm.LoadAsync();
    }

    private async void OnBackClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync("//board");

    private void OnUntilCleared(object? sender, EventArgs e)
    {
        _vm.Duration = AvailabilityDurationChoice.UntilCleared;
        PaintDuration();
    }

    private void OnOneHour(object? sender, EventArgs e)
    {
        _vm.Duration = AvailabilityDurationChoice.OneHour;
        PaintDuration();
    }

    private void OnEndOfDay(object? sender, EventArgs e)
    {
        _vm.Duration = AvailabilityDurationChoice.EndOfDay;
        PaintDuration();
    }

    private void PaintDuration()
    {
        var selected = Color.FromArgb("#5AA9FF");
        var idle = Color.FromArgb("#232D39");
        var onInk = Color.FromArgb("#0B0F14");
        var offInk = Color.FromArgb("#F3F6FA");
        UntilButton.BackgroundColor = _vm.Duration == AvailabilityDurationChoice.UntilCleared ? selected : idle;
        UntilButton.TextColor = _vm.Duration == AvailabilityDurationChoice.UntilCleared ? onInk : offInk;
        HourButton.BackgroundColor = _vm.Duration == AvailabilityDurationChoice.OneHour ? selected : idle;
        HourButton.TextColor = _vm.Duration == AvailabilityDurationChoice.OneHour ? onInk : offInk;
        EodButton.BackgroundColor = _vm.Duration == AvailabilityDurationChoice.EndOfDay ? selected : idle;
        EodButton.TextColor = _vm.Duration == AvailabilityDurationChoice.EndOfDay ? onInk : offInk;
    }

    private async void OnFlagClicked(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: MenuSearchHitDto hit })
        {
            await _vm.FlagAsync(hit);
        }
    }

    private async void OnClearClicked(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: AvailabilityItemDto item })
        {
            await _vm.ClearAsync(item);
        }
    }

    private static T Resolve<T>() where T : notnull
    {
        var services = IPlatformApplication.Current?.Services
            ?? throw new InvalidOperationException($"Service {typeof(T).Name} is not registered.");
        return services.GetRequiredService<T>();
    }
}
