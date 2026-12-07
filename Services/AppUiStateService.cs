using Momentum.Models;

namespace Momentum.Services;

public class AppUiStateService
{
    public bool IsCommandPaletteOpen { get; private set; }
    public bool IsTaskDrawerOpen { get; private set; }
    public TaskItem? DrawerEditingTask { get; private set; }
    public EnergyLevel DrawerDefaultEnergy { get; private set; } = EnergyLevel.Medium;

    public UserCheckIn CurrentCheckIn { get; } = new();

    public event Action? OnChange;

    public void OpenCommandPalette()
    {
        IsCommandPaletteOpen = true;
        NotifyStateChanged();
    }

    public void CloseCommandPalette()
    {
        if (!IsCommandPaletteOpen) return;
        IsCommandPaletteOpen = false;
        NotifyStateChanged();
    }

    public void ToggleCommandPalette()
    {
        IsCommandPaletteOpen = !IsCommandPaletteOpen;
        NotifyStateChanged();
    }

    public void OpenNewTaskDrawer(EnergyLevel? defaultEnergy = null)
    {
        IsCommandPaletteOpen = false;
        DrawerEditingTask = null;
        DrawerDefaultEnergy = defaultEnergy ?? CurrentCheckIn.CurrentEnergy;
        IsTaskDrawerOpen = true;
        NotifyStateChanged();
    }

    public void OpenEditTaskDrawer(TaskItem task)
    {
        IsCommandPaletteOpen = false;
        DrawerEditingTask = task.Clone();
        DrawerDefaultEnergy = task.EnergyLevel;
        IsTaskDrawerOpen = true;
        NotifyStateChanged();
    }

    public void CloseTaskDrawer()
    {
        if (!IsTaskDrawerOpen) return;
        IsTaskDrawerOpen = false;
        DrawerEditingTask = null;
        NotifyStateChanged();
    }

    public void UpdateCheckIn(EnergyLevel? energy = null, int? availableMinutes = null, MentalEffort? preferredEffort = null, bool clearPreferredEffort = false)
    {
        if (energy.HasValue) CurrentCheckIn.CurrentEnergy = energy.Value;
        if (availableMinutes.HasValue) CurrentCheckIn.AvailableMinutes = Math.Clamp(availableMinutes.Value, 5, 480);
        if (clearPreferredEffort) CurrentCheckIn.PreferredEffort = null;
        else if (preferredEffort.HasValue) CurrentCheckIn.PreferredEffort = preferredEffort.Value;

        NotifyStateChanged();
    }

    private void NotifyStateChanged() => OnChange?.Invoke();
}
