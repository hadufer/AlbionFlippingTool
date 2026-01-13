using System.Text.Json;
using System.Text.Json.Serialization;

namespace AlbionSniffer;

/// <summary>
/// Représente un ordre de marché capturé depuis le sniffer.
/// 
/// Structure de l'ID d'objet Albion Online:
/// - Format: T{tier}_{TYPE}_{SUBTYPE}@{enchant}
/// - Exemple: T8_HEAD_PLATE_SET1@3 = Casque de Gardien T8.3
/// 
/// La QUALITÉ n'est PAS incluse dans l'ID de l'item !
/// Elle est envoyée comme métadonnée séparée (QualityLevel: 1-5).
/// 
/// Mapping des qualités:
/// | Valeur | Français      | Anglais      | Bonus IP |
/// |--------|---------------|--------------|----------|
/// | 1      | Normale       | Normal       | +0       |
/// | 2      | Acceptable    | Good         | +20      |
/// | 3      | Admirable     | Outstanding  | +40      |
/// | 4      | Formidable    | Excellent    | +60      |
/// | 5      | Exceptionnelle| Masterpiece  | +100     |
/// </summary>
public class MarketOrder
{
    [JsonPropertyName("Id")]
    public long Id { get; set; }
    
    /// <summary>
    /// ID de l'item (ex: T8_HEAD_PLATE_SET1@3).
    /// Note: L'enchantement peut être inclus dans l'ID (@1, @2, @3) OU dans EnchantmentLevel.
    /// La qualité n'est JAMAIS dans l'ID, elle est dans QualityLevel.
    /// </summary>
    [JsonPropertyName("ItemTypeId")]
    public string? ItemTypeId { get; set; }
    
    [JsonPropertyName("ItemGroupTypeId")]
    public string? ItemGroupTypeId { get; set; }
    
    [JsonPropertyName("LocationId")]
    public string? LocationId { get; set; }
    
    /// <summary>
    /// Niveau de qualité de l'item (métadonnée séparée, pas dans l'ID).
    /// 1=Normal, 2=Good, 3=Outstanding, 4=Excellent, 5=Masterpiece
    /// </summary>
    [JsonPropertyName("QualityLevel")]
    public int QualityLevel { get; set; }
    
    /// <summary>
    /// Niveau d'enchantement (0=base, 1=.1, 2=.2, 3=.3).
    /// Peut aussi être déduit de l'ItemTypeId si présent (@1, @2, @3).
    /// </summary>
    [JsonPropertyName("EnchantmentLevel")]
    public int EnchantmentLevel { get; set; }
    
    [JsonPropertyName("UnitPriceSilver")]
    public long UnitPriceSilver { get; set; }
    
    [JsonPropertyName("Amount")]
    public int Amount { get; set; }
    
    [JsonPropertyName("AuctionType")]
    public string? AuctionType { get; set; } // "offer" = vente, "request" = achat
    
    [JsonPropertyName("Expires")]
    public DateTime? Expires { get; set; }
    
    /// <summary>
    /// Prix en argent (converti depuis UnitPriceSilver qui est en centimes).
    /// </summary>
    public decimal PriceSilver => UnitPriceSilver / 10000m;
    
    /// <summary>
    /// Nom de la qualité en anglais.
    /// </summary>
    public string QualityName => QualityLevel switch
    {
        1 => "Normal",
        2 => "Good",
        3 => "Outstanding",
        4 => "Excellent",
        5 => "Masterpiece",
        _ => "Normal"
    };
    
    public override string ToString()
    {
        return $"{ItemTypeId} @{EnchantmentLevel} Q{QualityLevel}({QualityName}) x{Amount} = {PriceSilver:N0} silver";
    }
}

/// <summary>
/// Cache des prix du marché pour un item donné.
/// </summary>
public class ItemPriceCache
{
    public string ItemId { get; set; } = "";
    public int EnchantmentLevel { get; set; }
    public decimal LowestSellPrice { get; set; }
    public decimal HighestBuyPrice { get; set; }
    public int AvailableQuantity { get; set; }
    public DateTime LastUpdated { get; set; }
}

/// <summary>
/// Gestionnaire des données de marché.
/// </summary>
public class MarketDataManager
{
    private readonly Dictionary<string, List<MarketOrder>> _ordersByItem = new();
    private readonly object _lock = new();
    
    /// <summary>
    /// Ajoute des ordres de marché depuis les données JSON capturées.
    /// </summary>
    public void AddOrders(IEnumerable<MarketOrder> orders)
    {
        lock (_lock)
        {
            foreach (var order in orders)
            {
                var key = $"{order.ItemTypeId}@{order.EnchantmentLevel}";
                if (!_ordersByItem.ContainsKey(key))
                    _ordersByItem[key] = new List<MarketOrder>();
                
                // Remplacer l'ordre existant avec le même ID ou ajouter
                _ordersByItem[key].RemoveAll(o => o.Id == order.Id);
                _ordersByItem[key].Add(order);
            }
        }
    }
    
    /// <summary>
    /// Parse les ordres depuis un tableau d'objets JSON.
    /// </summary>
    public List<MarketOrder> ParseOrders(object[] jsonObjects)
    {
        var orders = new List<MarketOrder>();
        
        foreach (var obj in jsonObjects)
        {
            try
            {
                string? json = obj?.ToString();
                if (string.IsNullOrEmpty(json)) continue;
                
                var order = JsonSerializer.Deserialize<MarketOrder>(json);
                if (order != null)
                    orders.Add(order);
            }
            catch
            {
                // Ignorer les erreurs de parsing
            }
        }
        
        return orders;
    }
    
    /// <summary>
    /// Récupère le prix de vente le plus bas pour un item.
    /// </summary>
    public decimal? GetLowestSellPrice(string itemId, int enchantmentLevel = 0)
    {
        var key = $"{itemId}@{enchantmentLevel}";
        lock (_lock)
        {
            if (!_ordersByItem.TryGetValue(key, out var orders))
                return null;
            
            var sellOrders = orders.Where(o => o.AuctionType == "offer").ToList();
            if (sellOrders.Count == 0) return null;
            
            return sellOrders.Min(o => o.PriceSilver);
        }
    }
    
    /// <summary>
    /// Récupère le prix d'achat le plus haut pour un item.
    /// </summary>
    public decimal? GetHighestBuyPrice(string itemId, int enchantmentLevel = 0)
    {
        var key = $"{itemId}@{enchantmentLevel}";
        lock (_lock)
        {
            if (!_ordersByItem.TryGetValue(key, out var orders))
                return null;
            
            var buyOrders = orders.Where(o => o.AuctionType == "request").ToList();
            if (buyOrders.Count == 0) return null;
            
            return buyOrders.Max(o => o.PriceSilver);
        }
    }
    
    /// <summary>
    /// Affiche un résumé des prix actuellement en cache.
    /// </summary>
    public void PrintSummary()
    {
        lock (_lock)
        {
            Console.WriteLine($"\n📊 Cache du marché: {_ordersByItem.Count} items, {_ordersByItem.Values.Sum(l => l.Count)} ordres");
            foreach (var (key, orders) in _ordersByItem.Take(10))
            {
                var sells = orders.Where(o => o.AuctionType == "offer").ToList();
                var buys = orders.Where(o => o.AuctionType == "request").ToList();
                Console.WriteLine($"   {key}: {sells.Count} ventes, {buys.Count} achats");
            }
        }
    }
}
