using System.Collections.Generic;

namespace AlbionSniffer;

public class AppSettings
{
    public List<SavedItem> SavedItems { get; set; } = new();
    public bool Enchant1 { get; set; } = true;
    public bool Enchant2 { get; set; } = true;
    public bool Enchant3 { get; set; } = true;
    public bool IncludeComponents { get; set; } = false;
    public bool IsPremium { get; set; } = false;
    public string MinProfit { get; set; } = "1000";
    
    // Calibration
    public int? CalibratedX { get; set; }
    public int? CalibratedY { get; set; }
    
    // Keybinds (stored as string representation of ConsoleKey)
    public string? CalibrationKey { get; set; }
    public string? StartSearchKey { get; set; }
    public string? ToggleSnifferKey { get; set; }
    public string? ReanalyzeKey { get; set; }
    public string? ClearKey { get; set; }
}

public class SavedItem
{
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string SubCategory { get; set; } = "";
    public int Tier { get; set; }
}
