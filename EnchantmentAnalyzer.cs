namespace AlbionSniffer;

/// <summary>
/// Niveaux de qualité des items dans Albion Online.
/// L'ordre est important : de la plus basse (Normal=1) à la plus haute (Masterpiece=5).
/// Source: https://wiki.albiononline.com/wiki/Quality
/// </summary>
public enum ItemQuality
{
    Normal = 1,       // +0 Item Power
    Good = 2,         // +20 Item Power
    Outstanding = 3,  // +40 Item Power
    Excellent = 4,    // +60 Item Power
    Masterpiece = 5   // +100 Item Power
}

/// <summary>
/// Analyseur d'opportunités d'enchantement.
/// Compare automatiquement les prix T4 vs T4.1, etc. et alerte si rentable.
/// Supporte le mode Premium et capture automatiquement les prix des composants.
/// IMPORTANT: Compare uniquement les items de même qualité ou inférieure pour le calcul de rentabilité.
/// </summary>
public class EnchantmentAnalyzer
{
    // Structure: "itemId@enchant@quality" -> prix
    private readonly Dictionary<string, decimal> _lowestPrices = new();
    private readonly HashSet<string> _alertedOpportunities = new();
    
    // Prix des composants par tier et type (.1 = Rune, .2 = Soul, .3 = Relic)
    // Stocke la liste des ordres pour calculer le coût réel selon la quantité
    private readonly Dictionary<string, List<MarketOrder>> _componentOrders = new();
    
    // Matériaux nécessaires par type d'équipement
    // 2H weapons = 384, 1H weapons = 288, Armor/Bags = 192, Helm/Boots/Cape/Offhand = 96
    public enum EquipmentType { TwoHanded, OneHanded, Armor, Light }
    
    /// <summary>
    /// Détecte le type d'équipement à partir de l'ID de l'item.
    /// </summary>
    private static (EquipmentType Type, int Materials, string Name) GetEquipmentInfo(string itemId)
    {
        var id = itemId.ToUpperInvariant();
        
        // Armes à deux mains (384)
        if (id.Contains("2H_") || id.Contains("GREATAXE") || id.Contains("HALBERD") || 
            id.Contains("HAMMER") || id.Contains("CLAYMORE") || id.Contains("STAFF") ||
            id.Contains("LONGBOW") || id.Contains("WARBOW") || id.Contains("BOW") ||
            id.Contains("CROSSBOW") || id.Contains("GREATMACE") || id.Contains("POLEHAMMER") ||
            id.Contains("QUARTERSTAFF") || id.Contains("SPEAR") || id.Contains("GLAIVE") ||
            id.Contains("PIKE") || id.Contains("SCYTHE") || id.Contains("CURSEDSTAFF") ||
            id.Contains("HOLYSTAFF") || id.Contains("NATURESTAFF") || id.Contains("FIRESTAFF") ||
            id.Contains("FROSTSTAFF") || id.Contains("ARCANESTAFF"))
        {
            return (EquipmentType.TwoHanded, 384, "2H");
        }
        
        // Armes à une main (288)
        if (id.Contains("1H_") || id.Contains("SWORD") || id.Contains("AXE") || 
            id.Contains("MACE") || id.Contains("DAGGER") || id.Contains("CLAW") ||
            id.Contains("RAPIER") || id.Contains("SICKLE") || id.Contains("FLAIL"))
        {
            return (EquipmentType.OneHanded, 288, "1H");
        }
        
        // Armures et sacs (192)
        if (id.Contains("_ARMOR_") || id.Contains("CHEST") || id.Contains("JACKET") ||
            id.Contains("ROBE") || id.Contains("BAG") || id.Contains("POUCH"))
        {
            return (EquipmentType.Armor, 192, "Armor");
        }
        
        // Équipement léger (96): casques, bottes, capes, off-hands
        if (id.Contains("HEAD") || id.Contains("HELMET") || id.Contains("HOOD") || id.Contains("COWL") ||
            id.Contains("SHOES") || id.Contains("BOOTS") || id.Contains("SANDALS") ||
            id.Contains("CAPE") || id.Contains("CLOAK") ||
            id.Contains("OFF_") || id.Contains("SHIELD") || id.Contains("BOOK") || 
            id.Contains("ORB") || id.Contains("TORCH") || id.Contains("HORN") ||
            id.Contains("TOTEM") || id.Contains("CENSER"))
        {
            return (EquipmentType.Light, 96, "Light");
        }
        
        // Par défaut: estimer comme armor (192)
        return (EquipmentType.Armor, 192, "?");
    }
    
    // IDs des composants d'enchantement
    private static readonly Dictionary<int, string> RuneIds = new()
    {
        { 4, "T4_RUNE" }, { 5, "T5_RUNE" }, { 6, "T6_RUNE" }, { 7, "T7_RUNE" }, { 8, "T8_RUNE" }
    };
    private static readonly Dictionary<int, string> SoulIds = new()
    {
        { 4, "T4_SOUL" }, { 5, "T5_SOUL" }, { 6, "T6_SOUL" }, { 7, "T7_SOUL" }, { 8, "T8_SOUL" }
    };
    private static readonly Dictionary<int, string> RelicIds = new()
    {
        { 4, "T4_RELIC" }, { 5, "T5_RELIC" }, { 6, "T6_RELIC" }, { 7, "T7_RELIC" }, { 8, "T8_RELIC" }
    };
    
    /// <summary>
    /// Mode Premium (moins de taxes sur le marché).
    /// Premium: 4% vente + 2.5% setup = 6.5% de taxe totale
    /// Non-Premium: 8% vente + 2.5% setup = 10.5% de taxe totale
    /// </summary>
    public bool IsPremium { get; set; } = false;
    
    /// <summary>
    /// Taux de taxe selon le mode Premium.
    /// </summary>
    public decimal MarketTaxPercent => IsPremium ? 0.065m : 0.105m;
    
    /// <summary>
    /// Profit minimum pour déclencher une alerte (en silver).
    /// </summary>
    public decimal MinProfitThreshold { get; set; } = 5000;
    
    /// <summary>
    /// Événement déclenché quand une opportunité rentable est trouvée.
    /// </summary>
    public event Action<ProfitOpportunity>? OnProfitableFound;
    
    /// <summary>
    /// Ajoute des ordres de marché et vérifie les opportunités.
    /// </summary>
    public void ProcessOrders(IEnumerable<MarketOrder> orders)
    {
        var componentUpdated = false;
        
        foreach (var order in orders)
        {
            if (string.IsNullOrEmpty(order.ItemTypeId)) continue;
            if (order.AuctionType != "offer") continue; // Seulement les ventes
            
            // Nettoyer l'itemId: enlever tout @ existant pour éviter les doublons
            var rawItemId = order.ItemTypeId;
            var cleanItemId = StripEnchantmentSuffix(rawItemId);
            
            // Récupérer la qualité de l'ordre (1=Normal à 5=Masterpiece, défaut=1 si non spécifié)
            var quality = order.QualityLevel > 0 ? order.QualityLevel : 1;
            
            // La clé utilise l'ID nettoyé + le niveau d'enchantement + la qualité
            // Format: "itemId@enchant@quality"
            var key = $"{cleanItemId}@{order.EnchantmentLevel}@{quality}";
            
            // Détecter les composants d'enchantement
            if (IsEnchantmentComponent(cleanItemId))
            {
                if (!_componentOrders.ContainsKey(cleanItemId))
                {
                    _componentOrders[cleanItemId] = new List<MarketOrder>();
                }
                
                // Mettre à jour l'ordre ou l'ajouter
                var itemOrders = _componentOrders[cleanItemId];
                itemOrders.RemoveAll(o => o.Id == order.Id);
                itemOrders.Add(order);
                
                // Garder seulement les ordres non expirés (optionnel, mais utile)
                // orders.RemoveAll(o => o.Expires.HasValue && o.Expires < DateTime.Now);
                
                componentUpdated = true;
            }
            
            // Garder le prix le plus bas pour chaque item (par enchant ET qualité)
            if (!_lowestPrices.ContainsKey(key) || order.PriceSilver < _lowestPrices[key])
            {
                _lowestPrices[key] = order.PriceSilver;
            }
        }
        
        // Recalculer toutes les opportunités si les prix des composants ont changé
        if (componentUpdated)
        {
            _alertedOpportunities.Clear(); // Réanalyser tout
        }
        
        // Vérifier les opportunités après chaque mise à jour
        CheckOpportunities();
    }
    
    /// <summary>
    /// Vérifie si un item est un composant d'enchantement.
    /// </summary>
    private static bool IsEnchantmentComponent(string itemId)
    {
        return itemId.Contains("RUNE") || itemId.Contains("SOUL") || itemId.Contains("RELIC");
    }
    
    /// <summary>
    /// Retourne le type de composant.
    /// </summary>
    private static string GetComponentType(string itemId)
    {
        if (itemId.Contains("RUNE")) return itemId.Replace("_", " ");
        if (itemId.Contains("SOUL")) return itemId.Replace("_", " ");
        if (itemId.Contains("RELIC")) return itemId.Replace("_", " ");
        return itemId;
    }
    
    /// <summary>
    /// Calcule le coût total pour une quantité précise de composants.
    /// Utilise les ordres disponibles du moins cher au plus cher.
    /// </summary>
    private (decimal TotalCost, decimal AveragePrice, bool IsInsufficient) GetComponentBatchCost(int tier, int enchantLevel, int quantityNeeded)
    {
        var componentId = enchantLevel switch
        {
            1 => RuneIds.GetValueOrDefault(tier, $"T{tier}_RUNE"),
            2 => SoulIds.GetValueOrDefault(tier, $"T{tier}_SOUL"),
            3 => RelicIds.GetValueOrDefault(tier, $"T{tier}_RELIC"),
            _ => RuneIds.GetValueOrDefault(tier, $"T{tier}_RUNE")
        };
        
        if (!_componentOrders.TryGetValue(componentId, out var orders) || orders.Count == 0)
        {
            // Fallback si pas de données sur les composants
            var defaultUnit = enchantLevel switch
            {
                1 => tier * 15,
                2 => tier * 40,
                3 => tier * 100,
                _ => tier * 15
            };
            return (defaultUnit * quantityNeeded, defaultUnit, true);
        }
        
        // Trier les ordres par prix croissant
        var sortedOrders = orders.OrderBy(o => o.PriceSilver).ToList();
        
        decimal totalCost = 0;
        int remainingNeeded = quantityNeeded;
        
        foreach (var order in sortedOrders)
        {
            int toTake = Math.Min(remainingNeeded, order.Amount);
            totalCost += toTake * order.PriceSilver;
            remainingNeeded -= toTake;
            
            if (remainingNeeded <= 0) break;
        }
        
        bool isInsufficient = remainingNeeded > 0;
        
        // Si insuffisant, estimer le reste au prix le plus cher connu
        if (isInsufficient)
        {
            var fallbackPrice = sortedOrders.Last().PriceSilver;
            totalCost += remainingNeeded * fallbackPrice;
        }
        
        return (totalCost, totalCost / quantityNeeded, isInsufficient);
    }
    
    /// <summary>
    /// Retourne le nom de la qualité.
    /// </summary>
    public static string GetQualityName(int qualityLevel)
    {
        return qualityLevel switch
        {
            1 => "Normal",
            2 => "Good",
            3 => "Outstanding",
            4 => "Excellent",
            5 => "Masterpiece",
            _ => "Normal"
        };
    }
    
    /// <summary>
    /// Vérifie toutes les opportunités d'enchantement.
    /// IMPORTANT: Compare uniquement les items de même qualité ou de qualité inférieure.
    /// Pour être rentable, on achète un item base de qualité Q, on l'enchante,
    /// et on le vend en tant qu'item enchanté de qualité <= Q.
    /// </summary>
    private void CheckOpportunities()
    {
        // Grouper par item de base (sans le @enchant@quality)
        var itemGroups = _lowestPrices
            .Where(kv => !IsEnchantmentComponent(GetBaseItemId(kv.Key))) // Exclure les composants
            .GroupBy(kv => GetBaseItemId(kv.Key))
            .Where(g => g.Count() > 1); // Au moins 2 versions
        
        foreach (var group in itemGroups)
        {
            // Construire un dictionnaire (enchantLevel, quality) -> prix
            var versions = group.ToDictionary(
                kv => (Enchant: GetEnchantLevel(kv.Key), Quality: GetQualityLevel(kv.Key)),
                kv => kv.Value
            );
            
            // Vérifier chaque niveau d'enchantement possible
            for (int fromLevel = 0; fromLevel <= 2; fromLevel++)
            {
                int toLevel = fromLevel + 1;
                
                // Pour chaque qualité de l'item de base qu'on peut acheter
                for (int baseQuality = 1; baseQuality <= 5; baseQuality++)
                {
                    if (!versions.TryGetValue((fromLevel, baseQuality), out var basePrice))
                        continue;
                    
                    // Chercher le meilleur prix de vente pour l'item enchanté
                    // avec une qualité <= à la qualité de base (car l'enchantement ne change pas la qualité)
                    decimal? bestEnchantedPrice = null;
                    int sellQuality = 0;
                    
                    // On peut vendre à la même qualité ou inférieure
                    // On cherche le meilleur prix parmi les qualités <= baseQuality
                    for (int q = baseQuality; q >= 1; q--)
                    {
                        if (versions.TryGetValue((toLevel, q), out var price))
                        {
                            // Prendre le prix le plus élevé (on veut maximiser le profit)
                            if (!bestEnchantedPrice.HasValue || price > bestEnchantedPrice.Value)
                            {
                                bestEnchantedPrice = price;
                                sellQuality = q;
                            }
                        }
                    }
                    
                    if (!bestEnchantedPrice.HasValue)
                        continue;
                    
                    var opportunity = CalculateProfit(group.Key, fromLevel, toLevel, basePrice, bestEnchantedPrice.Value, baseQuality, sellQuality);
                    
                    if (opportunity.Profit >= MinProfitThreshold)
                    {
                        var alertKey = $"{group.Key}_{fromLevel}_{toLevel}_Q{baseQuality}to{sellQuality}_{(int)opportunity.Profit}";
                        
                        // Ne pas alerter deux fois pour la même opportunité
                        if (!_alertedOpportunities.Contains(alertKey))
                        {
                            _alertedOpportunities.Add(alertKey);
                            OnProfitableFound?.Invoke(opportunity);
                            DisplayOpportunity(opportunity);
                        }
                    }
                }
            }
        }
    }
    
    private ProfitOpportunity CalculateProfit(string baseItemId, int fromLevel, int toLevel, decimal basePrice, decimal enchantedPrice, int buyQuality = 1, int sellQuality = 1)
    {
        // Extraire le tier et le type d'équipement
        var tier = ExtractTier(baseItemId);
        var equipmentInfo = GetEquipmentInfo(baseItemId);
        var materialsNeeded = equipmentInfo.Materials;
        
        var (totalComponentCost, averagePrice, isInsufficient) = GetComponentBatchCost(tier, toLevel, materialsNeeded);
        var componentName = toLevel switch { 1 => "Runes", 2 => "Souls", 3 => "Relics", _ => "Runes" };
        
        // Coût total
        var totalCost = basePrice + totalComponentCost;
        
        // Taxe sur la vente (dépend du mode Premium)
        var tax = enchantedPrice * MarketTaxPercent;
        
        // Profit net
        var profit = enchantedPrice - totalCost - tax;
        var profitPercent = totalCost > 0 ? (profit / totalCost) * 100 : 0;
        
        return new ProfitOpportunity
        {
            ItemId = baseItemId,
            FromLevel = fromLevel,
            ToLevel = toLevel,
            BasePrice = basePrice,
            EnchantedPrice = enchantedPrice,
            ComponentName = componentName,
            ComponentPrice = averagePrice,
            MaterialsNeeded = materialsNeeded,
            EquipmentTypeName = equipmentInfo.Name,
            TotalComponentCost = totalComponentCost,
            Tax = tax,
            TaxPercent = MarketTaxPercent,
            IsPremium = IsPremium,
            Profit = profit,
            ProfitPercent = profitPercent,
            BuyQuality = buyQuality,
            SellQuality = sellQuality,
            IsMaterialLimited = isInsufficient
        };
    }
    
    private void DisplayOpportunity(ProfitOpportunity op)
    {
        Console.WriteLine();
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("╔══════════════════════════════════════════════════════════════╗");
        Console.WriteLine("║  💰 OPPORTUNITÉ D'ENCHANTEMENT RENTABLE DÉTECTÉE !           ║");
        Console.WriteLine("╚══════════════════════════════════════════════════════════════╝");
        Console.ResetColor();
        
        var itemName = ItemDataManager.Instance.GetItemName(op.ItemId);
        var buyQualityName = GetQualityName(op.BuyQuality);
        var sellQualityName = GetQualityName(op.SellQuality);
        
        Console.WriteLine($"  📦 Item: {itemName}");
        Console.WriteLine($"  🔮 Enchantement: .{op.FromLevel} → .{op.ToLevel}");
        Console.WriteLine($"  ⭐ Qualité: {buyQualityName} (achat) → {sellQualityName} (vente)");
        Console.WriteLine($"  👤 Mode: {(op.IsPremium ? "PREMIUM ⭐" : "Standard")} (Taxe: {op.TaxPercent:P1})");
        if (op.IsMaterialLimited)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine("  ⚠️ ATTENTION: Quantité de composants insuffisante au prix affiché !");
            Console.ResetColor();
        }
        Console.WriteLine();
        Console.WriteLine($"  💵 Coûts:");
        Console.WriteLine($"     Achat item .{op.FromLevel} ({buyQualityName}): {op.BasePrice,10:N0} silver");
        Console.WriteLine($"     {op.MaterialsNeeded}x {op.ComponentName}:         {op.TotalComponentCost,10:N0} silver ({op.ComponentPrice:N0}/u)");
        Console.WriteLine($"     ─────────────────────────────────");
        Console.WriteLine($"     Coût total:           {op.BasePrice + op.TotalComponentCost,10:N0} silver");
        Console.WriteLine();
        Console.WriteLine($"  💵 Vente:");
        Console.WriteLine($"     Vente item .{op.ToLevel} ({sellQualityName}): {op.EnchantedPrice,10:N0} silver");
        Console.WriteLine($"     Taxe ({op.TaxPercent:P0}):           {op.Tax,10:N0} silver");
        Console.WriteLine($"     ─────────────────────────────────");
        
        Console.ForegroundColor = op.Profit > 0 ? ConsoleColor.Green : ConsoleColor.Red;
        Console.WriteLine($"     💰 PROFIT NET:        {op.Profit,10:N0} silver ({op.ProfitPercent:+0.0}%)");
        Console.ResetColor();
        Console.WriteLine();
    }
    
    /// <summary>
    /// Extrait l'ID de base de l'item (sans @enchant@quality).
    /// Format de clé: "itemId@enchant@quality"
    /// </summary>
    private static string GetBaseItemId(string keyWithEnchantAndQuality)
    {
        var firstAtIndex = keyWithEnchantAndQuality.IndexOf('@');
        return firstAtIndex > 0 ? keyWithEnchantAndQuality[..firstAtIndex] : keyWithEnchantAndQuality;
    }
    
    /// <summary>
    /// Extrait le niveau d'enchantement de la clé.
    /// Format de clé: "itemId@enchant@quality"
    /// </summary>
    private static int GetEnchantLevel(string keyWithEnchantAndQuality)
    {
        var parts = keyWithEnchantAndQuality.Split('@');
        if (parts.Length >= 2 && int.TryParse(parts[1], out var level))
            return level;
        return 0;
    }
    
    /// <summary>
    /// Extrait le niveau de qualité de la clé.
    /// Format de clé: "itemId@enchant@quality"
    /// </summary>
    private static int GetQualityLevel(string keyWithEnchantAndQuality)
    {
        var parts = keyWithEnchantAndQuality.Split('@');
        if (parts.Length >= 3 && int.TryParse(parts[2], out var quality))
            return quality;
        return 1; // Normal par défaut
    }
    
    private static int ExtractTier(string itemId)
    {
        if (itemId.StartsWith("T") && itemId.Length > 1 && char.IsDigit(itemId[1]))
            return itemId[1] - '0';
        return 4;
    }
    
    private static string FormatItemName(string itemId)
    {
        return ItemDataManager.Instance.GetItemName(itemId);
    }
    
    /// <summary>
    /// Enlève le suffixe d'enchantement (@0, @1, etc.) d'un ItemId.
    /// </summary>
    private static string StripEnchantmentSuffix(string itemId)
    {
        var atIndex = itemId.IndexOf('@');
        return atIndex > 0 ? itemId[..atIndex] : itemId;
    }
    
    /// <summary>
    /// Affiche un résumé des prix des composants.
    /// </summary>
    public void PrintComponentPrices()
    {
        Console.WriteLine($"\n💎 Status des composants en cache:");
        foreach (var (id, orders) in _componentOrders.OrderBy(p => p.Key))
        {
            var totalQty = orders.Sum(o => o.Amount);
            var minPrice = orders.Min(o => o.PriceSilver);
            Console.WriteLine($"   {id}: {totalQty,5} unités (min: {minPrice:N0} silver)");
        }
    }
    
    /// <summary>
    /// Efface les alertes déjà émises pour permettre une réanalyse.
    /// </summary>
    public void ClearAlerts()
    {
        _alertedOpportunities.Clear();
    }
    
    /// <summary>
    /// Force une réanalyse de toutes les opportunités.
    /// </summary>
    public void ForceReanalyze()
    {
        CheckOpportunities();
    }
    
    /// <summary>
    /// Retourne des statistiques de debug.
    /// </summary>
    public string GetDebugStats()
    {
        // Compter les items par enchantement
        var itemCount = _lowestPrices.Count;
        
        // Combien d'items ont plusieurs versions
        var itemsWithMultipleVersions = _lowestPrices
            .Where(kv => !IsEnchantmentComponent(GetBaseItemId(kv.Key)))
            .GroupBy(kv => GetBaseItemId(kv.Key))
            .Count(g => g.Count() > 1);
        
        // Items uniques
        var uniqueItems = _lowestPrices
            .Where(kv => !IsEnchantmentComponent(GetBaseItemId(kv.Key)))
            .Select(kv => GetBaseItemId(kv.Key))
            .Distinct()
            .Count();
        
        return $"Prix: {itemCount} | Items: {uniqueItems} | Comparables: {itemsWithMultipleVersions} | Seuil: {MinProfitThreshold:N0}";
    }
}

public class ProfitOpportunity
{
    public string ItemId { get; set; } = "";
    public int FromLevel { get; set; }
    public int ToLevel { get; set; }
    public decimal BasePrice { get; set; }
    public decimal EnchantedPrice { get; set; }
    public string ComponentName { get; set; } = "Runes";
    public decimal ComponentPrice { get; set; }
    public int MaterialsNeeded { get; set; }
    public string EquipmentTypeName { get; set; } = "";
    public decimal TotalComponentCost { get; set; }
    public decimal Tax { get; set; }
    public decimal TaxPercent { get; set; }
    public bool IsPremium { get; set; }
    public decimal Profit { get; set; }
    public decimal ProfitPercent { get; set; }
    
    /// <summary>
    /// Qualité de l'item acheté (1=Normal à 5=Masterpiece).
    /// </summary>
    public int BuyQuality { get; set; } = 1;
    
    /// <summary>
    /// Qualité de l'item vendu (doit être <= BuyQuality).
    /// </summary>
    public int SellQuality { get; set; } = 1;
    
    /// <summary>
    /// Indique si les composants en vente sont insuffisants pour l'enchantement.
    /// </summary>
    public bool IsMaterialLimited { get; set; }
}
