using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AlbionSniffer;

public class ItemDataManager
{
    private static readonly Lazy<ItemDataManager> _instance = new(() => new ItemDataManager());
    public static ItemDataManager Instance => _instance.Value;

    private Dictionary<string, AlbionItemInfo> _items = new();
    private bool _isLoaded = false;

    private ItemDataManager() { }

    public void Load(string filePath)
    {
        if (_isLoaded) return;

        try
        {
            if (!File.Exists(filePath))
            {
                System.Diagnostics.Debug.WriteLine($"Items file not found: {filePath}");
                return;
            }

            var json = File.ReadAllText(filePath);
            var items = JsonSerializer.Deserialize<List<AlbionItem>>(json);

            if (items != null)
            {
                var distinctItems = items
                    .Where(i => i.UniqueName != null && i.LocalizedNames != null && i.LocalizedNames.ContainsKey("EN-US"))
                    .Select(i => {
                        var (cat, sub) = DeriveCategory(i.UniqueName);
                        return new AlbionItemInfo 
                        { 
                            UniqueName = i.UniqueName, 
                            Name = i.LocalizedNames!["EN-US"],
                            Category = cat,
                            SubCategory = sub,
                            Tier = ExtractTier(i.UniqueName)
                        };
                    });

                foreach (var item in distinctItems)
                {
                    _items.TryAdd(item.UniqueName, item);
                }
            }

            _isLoaded = true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error loading items: {ex.Message}");
        }
    }

    public string GetItemName(string uniqueName)
    {
        if (string.IsNullOrEmpty(uniqueName)) return "Unknown Item";
        
        var cleanId = uniqueName;
        var atIndex = uniqueName.IndexOf('@');
        if (atIndex > 0) cleanId = uniqueName[..atIndex];

        if (_items.TryGetValue(cleanId, out var info))
        {
            return info.Name;
        }

        return FormatFallbackName(uniqueName);
    }

    public List<AlbionItemInfo> GetItems()
    {
        return _items.Values.ToList();
    }

    private static (string Category, string SubCategory) DeriveCategory(string uniqueName)
    {
        var id = uniqueName.ToUpperInvariant();
        
        // Artifacts (Handle these first to avoid matching them as weapons/armor)
        if (id.Contains("ARTEFACT") || id.Contains("RUNESTONE") || id.Contains("_ESSENCE_")) return ("Artifacts", "Artifact");

        // Tools
        if (id.Contains("_TOOL_"))
        {
            if (id.Contains("_AXE")) return ("Tools", "Axe");
            if (id.Contains("_PICK")) return ("Tools", "Pickaxe");
            if (id.Contains("_HAMMER")) return ("Tools", "Stone Hammer");
            if (id.Contains("_SICKLE")) return ("Tools", "Sickle");
            if (id.Contains("_KNIFE")) return ("Tools", "Skinning Knife");
            if (id.Contains("_FISHING")) return ("Tools", "Fishing Rod");
            if (id.Contains("_DEMOLITIONHAMMER")) return ("Tools", "Demolition Hammer");
            return ("Tools", "Other");
        }

        // Weapons
        if (id.Contains("_MAIN_") || id.Contains("_2H_")) 
        {
            if (id.Contains("_BOW")) return ("Weapons", "Bow");
            if (id.Contains("_CROSSBOW")) return ("Weapons", "Crossbow");
            
            // Melee
            if (id.Contains("_AXE") || id.Contains("_HALBERD") || id.Contains("_SCYTHE")) return ("Weapons", "Axe");
            if (id.Contains("_DAGGER")) return ("Weapons", "Dagger");
            if (id.Contains("_HAMMER") || id.Contains("_MAUL") || id.Contains("_FORGEHAMMER")) return ("Weapons", "Hammer");
            if (id.Contains("_MACE") || id.Contains("_FLAIL") || id.Contains("_BEDROCKMACE") || id.Contains("_MORNINGSTAR")) return ("Weapons", "Mace");
            if (id.Contains("_SWORD") || id.Contains("_CLAYMORE") || id.Contains("_SCIMITAR") || id.Contains("_CLEAVER") || id.Contains("_DUALSCIMITAR")) return ("Weapons", "Sword");
            if (id.Contains("_SPEAR") || id.Contains("_LANCE") || id.Contains("_PIKE") || id.Contains("_GLAIVE") || id.Contains("_TRIDENT")) return ("Weapons", "Spear");
            if (id.Contains("_KNUCKLES") || id.Contains("_GLOVES") || id.Contains("_HAND_")) return ("Weapons", "War Gloves");
            if (id.Contains("_QUARTERSTAFF") || id.Contains("_IRONCLADSTAFF") || id.Contains("_DOUBLEBLADEDSTAFF") || id.Contains("_BLACKMONKSTAFF") || id.Contains("_SOULSCYTHE") || id.Contains("_STAFFOFBALANCE") || id.Contains("_GRAILSEEKER")) return ("Weapons", "Quarterstaff");
            
            // Magic
            if (id.Contains("_ARCANESTAFF")) return ("Weapons", "Arcane Staff");
            if (id.Contains("_CURSEDSTAFF")) return ("Weapons", "Cursed Staff");
            if (id.Contains("_FIRESTAFF")) return ("Weapons", "Fire Staff");
            if (id.Contains("_FROSTSTAFF")) return ("Weapons", "Frost Staff");
            if (id.Contains("_HOLYSTAFF")) return ("Weapons", "Holy Staff");
            if (id.Contains("_NATURESTAFF")) return ("Weapons", "Nature Staff");
            if (id.Contains("_SHAPESHIFTER")) return ("Weapons", "Shapeshifter");
            
            // Fallback for generic staffs if not matched above
            if (id.Contains("_STAFF")) return ("Weapons", "Staff (Generic)");
            
            return ("Weapons", "Other");
        }

        if (id.Contains("_HEAD_") || id.Contains("_HELMET_")) return ("Armors", id.Contains("_PLATE") ? "Plate Head" : id.Contains("_LEATHER") ? "Leather Head" : "Cloth Head");
        if (id.Contains("_ARMOR_") || id.Contains("_CHEST_")) return ("Armors", id.Contains("_PLATE") ? "Plate Chest" : id.Contains("_LEATHER") ? "Leather Chest" : "Cloth Chest");
        if (id.Contains("_SHOES_") || id.Contains("_BOOTS_")) return ("Armors", id.Contains("_PLATE") ? "Plate Shoes" : id.Contains("_LEATHER") ? "Leather Shoes" : "Cloth Shoes");
        
        // Accessories and Off-hands
        if (id.Contains("_CAPE") || id.Contains("_CLOAK")) return ("Accessories", "Cape"); // Removed underscore to catch T4_CAPE
        if (id.Contains("_BAG")) return ("Accessories", "Bag");
        
        if (id.Contains("_OFF_"))
        {
             if (id.Contains("_SHIELD")) return ("Off-Hand", "Shield");
             if (id.Contains("_BOOK") || id.Contains("_ORB") || id.Contains("_TOME") || id.Contains("_CENSER")) return ("Off-Hand", "Tome/Orb");
             if (id.Contains("_TORCH") || id.Contains("_HORN")) return ("Off-Hand", "Torch/Horn");
             if (id.Contains("_TOTEM")) return ("Off-Hand", "Totem");
             return ("Off-Hand", "Other");
        }
        
        // Consumables
        if (id.Contains("_POTION_")) return ("Consumables", "Potion");
        if (id.Contains("_MEAL_") || id.Contains("_FOOD_")) return ("Consumables", "Food");
        if (id.Contains("_SCROLL_")) return ("Consumables", "Map/Scroll");
        
        // Mounts
        if (id.Contains("_MOUNT_") || id.Contains("_HORSE_") || id.Contains("_OX_")) return ("Mounts", "Mount");
        
        // Materials / Resources
        if (id.Contains("_RUNE") || id.Contains("_SOUL") || id.Contains("_RELIC") || id.Contains("_SHARD_")) return ("Materials", "Enchanting");
        
        // Refined Resources
        if (id.Contains("_PLANKS") || id.Contains("_METALBAR") || id.Contains("_LEATHER") || id.Contains("_CLOTH") || id.Contains("_STONEBLOCK"))
             return ("Materials", "Refined");

        // Raw Resources
        if (id.Contains("_ORE") || id.Contains("_WOOD") || id.Contains("_STONE") || id.Contains("_FIBER") || id.Contains("_HIDE")) return ("Materials", "Raw");
        
        return ("Other", "Misc");
    }

    public List<string> GetAllItemNames()
    {
        return _items.Values.Select(i => i.Name).Distinct().OrderBy(n => n).ToList();
    }

    private static string FormatFallbackName(string itemId)
    {
        return itemId.Replace("_", " ");
    }

    private static int ExtractTier(string itemId)
    {
        if (string.IsNullOrEmpty(itemId)) return 0;
        if (itemId.StartsWith("T") && itemId.Length > 1 && char.IsDigit(itemId[1]))
            return itemId[1] - '0';
        return 0;
    }

    private class AlbionItem
    {
        [JsonPropertyName("UniqueName")]
        public string UniqueName { get; set; } = "";

        [JsonPropertyName("LocalizedNames")]
        public Dictionary<string, string>? LocalizedNames { get; set; }
    }
}

public class AlbionItemInfo
{
    public string UniqueName { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string SubCategory { get; set; } = "";
    public int Tier { get; set; }
}
