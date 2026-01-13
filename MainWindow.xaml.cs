using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using SharpPcap;

namespace AlbionSniffer;

public partial class MainWindow : Window, INotifyPropertyChanged
{
    private PacketSniffer? _sniffer;
    private EnchantmentAnalyzer? _analyzer;
    private DispatcherTimer _sessionTimer;
    private DateTime _sessionStart;
    private bool _isRunning;
    private int _packetCount;
    private int _selectedDeviceIndex;
    private GlobalKeyboardHook _keyboardHook;

    // Configurable shortcuts
    private ConsoleKey _calibrationKey = ConsoleKey.F9;
    private ConsoleKey? _startSearchKey = null;
    private ConsoleKey? _toggleSnifferKey = null;
    private ConsoleKey? _reanalyzeKey = null;
    private ConsoleKey? _clearKey = null;
    private string? _recordingAction = null;

    // Automation state
    private bool _isAutomationRunning = false;
    private CancellationTokenSource? _automationCts;

    // List for selection hierarchy
    public ObservableCollection<string> MainCategories { get; } = new();
    public ObservableCollection<string> SubCategories { get; } = new();
    public ObservableCollection<string> Tiers { get; } = new();
    public ObservableCollection<ItemViewModel> AvailableItems { get; } = new();
    public ObservableCollection<ItemViewModel> AutomationSelectedItems { get; } = new();

    private string? _selectedMainCategory;
    public string? SelectedMainCategory
    {
        get => _selectedMainCategory;
        set { _selectedMainCategory = value; OnPropertyChanged(); UpdateSubCategories(); }
    }

    private string? _selectedSubCategory;
    public string? SelectedSubCategory
    {
        get => _selectedSubCategory;
        set { _selectedSubCategory = value; OnPropertyChanged(); UpdateTiers(); }
    }

    private string? _selectedTier;
    public string? SelectedTier
    {
        get => _selectedTier;
        set { _selectedTier = value; OnPropertyChanged(); UpdateAvailableItems(); }
    }

    // Selected enchantments
    private bool _enchant1;
    public bool Enchant1 { get => _enchant1; set { _enchant1 = value; OnPropertyChanged(); } }
    private bool _enchant2;
    public bool Enchant2 { get => _enchant2; set { _enchant2 = value; OnPropertyChanged(); } }
    private bool _enchant3;
    public bool Enchant3 { get => _enchant3; set { _enchant3 = value; OnPropertyChanged(); } }

    private bool _includeComponents;
    public bool IncludeComponents { get => _includeComponents; set { _includeComponents = value; OnPropertyChanged(); } }

    // Automation properties
    private int? _calibratedX;
    private int? _calibratedY;
    private List<ItemViewModel> _allAutomationItems = new();
    private ObservableCollection<ItemViewModel> _automationFilteredItems = new();

    public int? CalibratedX 
    { 
        get => _calibratedX; 
        set { _calibratedX = value; OnPropertyChanged(); UpdateCalibrationUI(); }
    }
    public int? CalibratedY 
    { 
        get => _calibratedY; 
        set { _calibratedY = value; OnPropertyChanged(); UpdateCalibrationUI(); }
    }
    
    public ObservableCollection<ItemViewModel> AutomationFilteredItems
    {
        get => _automationFilteredItems;
        set { _automationFilteredItems = value; OnPropertyChanged(); }
    }
    
    // Collections for DataGrids
    private List<PriceItem> _allPrices = new(); // Complete data source
    private int _currentPage = 1;
    private const int _itemsPerPage = 50;
    
    private ObservableCollection<PriceItem> Prices { get; } = new();
    
    // Pagination Opportunities
    private List<OpportunityItem> _allOpportunities = new();
    private int _currentOppPage = 1;
    public ObservableCollection<OpportunityItem> Opportunities { get; } = new();
    
    public ObservableCollection<ComponentItem> Components { get; } = new();
    
    public MainWindow()
    {
        InitializeComponent();
        
        PricesDataGrid.ItemsSource = Prices;
        OpportunitiesDataGrid.ItemsSource = Opportunities;
        ComponentsDataGrid.ItemsSource = Components;
        
        // Timer for session
        _sessionTimer = new DispatcherTimer();
        _sessionTimer.Interval = TimeSpan.FromSeconds(1);
        _sessionTimer.Tick += (s, e) => UpdateSessionTime();

        // Initialize item data
        ItemDataManager.Instance.Load("items.json");

        // Initialize automated search
        InitializeAutomation();
        
        // Initialize keyboard hook
        _keyboardHook = new GlobalKeyboardHook();
        _keyboardHook.KeyPressed += OnGlobalKeyPressed;
        _keyboardHook.Start();


        DataContext = this;
        LoadSettings();
        Log("Application started. F9 to calibrate mouse.");
    }

    private void InitializeAutomation()
    {
        var items = ItemDataManager.Instance.GetItems();
        _allAutomationItems.Clear();
        
        // We only want unique items by name for the search list
        foreach (var item in items.DistinctBy(i => i.Name))
        {
            _allAutomationItems.Add(new ItemViewModel 
            { 
                Name = item.Name, 
                Category = item.Category,
                SubCategory = item.SubCategory,
                Tier = item.Tier
            });
        }

        MainCategories.Clear();
        MainCategories.Add("All");
        foreach (var cat in _allAutomationItems.Select(i => i.Category).Distinct().OrderBy(c => c))
        {
            MainCategories.Add(cat);
        }
        SelectedMainCategory = "All";
        Log($"📥 {_allAutomationItems.Count} items loaded into menus.");
    }

    private void UpdateSubCategories()
    {
        SubCategories.Clear();
        SubCategories.Add("All");

        var filtered = _allAutomationItems.AsEnumerable();
        if (SelectedMainCategory != "All")
            filtered = filtered.Where(i => i.Category == SelectedMainCategory);

        foreach (var sub in filtered.Select(i => i.SubCategory).Distinct().OrderBy(s => s))
        {
            SubCategories.Add(sub);
        }
        SelectedSubCategory = "All";
    }

    private void UpdateTiers()
    {
        Tiers.Clear();
        Tiers.Add("All");

        var filtered = _allAutomationItems.AsEnumerable();
        if (SelectedMainCategory != "All")
            filtered = filtered.Where(i => i.Category == SelectedMainCategory);
        if (SelectedSubCategory != "All")
            filtered = filtered.Where(i => i.SubCategory == SelectedSubCategory);

        foreach (var tier in filtered.Select(i => i.Tier).Distinct().OrderBy(t => t))
        {
            Tiers.Add(tier == 0 ? "Default" : $"T{tier}");
        }
        SelectedTier = "All";
    }

    private void UpdateAvailableItems()
    {
        AvailableItems.Clear();
        AvailableItems.Add(new ItemViewModel { Name = "--- Add All ---" });

        var filtered = _allAutomationItems.AsEnumerable();
        if (SelectedMainCategory != "All")
            filtered = filtered.Where(i => i.Category == SelectedMainCategory);
        
        if (SelectedSubCategory != "All")
            filtered = filtered.Where(i => i.SubCategory == SelectedSubCategory);

        if (SelectedTier != "All" && SelectedTier != null)
        {
            if (SelectedTier == "Default")
                filtered = filtered.Where(i => i.Tier == 0);
            else if (int.TryParse(SelectedTier.Substring(1), out var t))
                filtered = filtered.Where(i => i.Tier == t);
        }

        foreach (var item in filtered.OrderBy(i => i.Name))
        {
            AvailableItems.Add(item);
        }
        ItemSelector.SelectedIndex = 0;
    }
    
    private void StartButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isRunning)
        {
            StopCapture();
        }
        else
        {
            ShowDeviceSelection();
        }
    }
    
    private void ShowDeviceSelection()
    {
        var devices = CaptureDeviceList.Instance;
        if (devices.Count == 0)
        {
            MessageBox.Show("No network interface found.\nMake sure Npcap is installed.", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        
        // Create a simple selection window
        var dialog = new Window
        {
            Title = "Network Interface Selection",
            Width = 500,
            Height = 300,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            Background = (Brush)FindResource("BackgroundBrush")
        };
        
        var listBox = new System.Windows.Controls.ListBox
        {
            Margin = new Thickness(10)
        };
        
        foreach (var device in devices)
        {
            listBox.Items.Add($"{device.Description}");
        }
        
        listBox.SelectedIndex = 0;
        
        var button = new System.Windows.Controls.Button
        {
            Content = "Select",
            Margin = new Thickness(10),
            Padding = new Thickness(20, 8, 20, 8),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        
        button.Click += (s, e) =>
        {
            if (listBox.SelectedIndex >= 0)
            {
                _selectedDeviceIndex = listBox.SelectedIndex;
                dialog.DialogResult = true;
                dialog.Close();
            }
        };
        
        var panel = new System.Windows.Controls.DockPanel();
        System.Windows.Controls.DockPanel.SetDock(button, System.Windows.Controls.Dock.Bottom);
        panel.Children.Add(button);
        panel.Children.Add(listBox);
        
        dialog.Content = panel;
        
        if (dialog.ShowDialog() == true)
        {
            StartCapture();
        }
    }
    
    private void StartCapture()
    {
        try
        {
            // Initialize analyzer
            _analyzer = new EnchantmentAnalyzer();
            _analyzer.IsPremium = PremiumCheck.IsChecked ?? false;
            
            if (decimal.TryParse(MinProfitTextBox.Text, out var minProfit))
                _analyzer.MinProfitThreshold = minProfit;
            
            _analyzer.OnProfitableFound += OnOpportunityFound;
            
            // Initialize sniffer
            _sniffer = new PacketSniffer(debugMode: false);
            
            _sniffer.PacketReceived += OnPacketReceived;
            _sniffer.MarketDataReceived += OnMarketData;
            
            // Start capture
            _sniffer.Start(_selectedDeviceIndex, noFilter: true);
            
            _isRunning = true;
            _sessionStart = DateTime.Now;
            _sessionTimer.Start();
            _packetCount = 0;
            
            var devices = CaptureDeviceList.Instance;
            UpdateStatus(true, "Connected");
            StartButton.Content = "⏹ Stop";
            Log($"Capture started on {devices[_selectedDeviceIndex].Description}");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erreur de démarrage: {ex.Message}", "Erreur", 
                MessageBoxButton.OK, MessageBoxImage.Error);
            Log($"ERREUR: {ex.Message}");
        }
    }
    
    private void StopCapture()
    {
        _sniffer?.Stop();
        _sessionTimer.Stop();
        _isRunning = false;
        
        UpdateStatus(false, "Disconnected");
        StartButton.Content = "▶ Start";
        Log("Capture stopped.");
    }
    
    private void OnPacketReceived(string type, int code, Dictionary<byte, object> parameters)
    {
        Dispatcher.Invoke(() =>
        {
            _packetCount++;
            StatPackets.Text = _packetCount.ToString("N0");
        });
    }
    
    private void OnMarketData(string opName, Dictionary<byte, object> parameters)
    {
        Dispatcher.Invoke(() =>
        {
            Log($"📦 Market data received ({opName})");
            
            // Parse orders
            if (parameters.TryGetValue(0, out var data))
            {
                var orders = ParseMarketOrders(data);
                if (orders.Count > 0)
                {
                    ProcessMarketOrders(orders);
                    _analyzer?.ProcessOrders(orders);
                    Log($"   ✅ {orders.Count} orders parsed");
                }
            }
        });
    }
    
    private List<MarketOrder> ParseMarketOrders(object data)
    {
        var orders = new List<MarketOrder>();
        
        try
        {
            if (data is string[] strArray)
            {
                foreach (var json in strArray)
                {
                    try
                    {
                        var order = System.Text.Json.JsonSerializer.Deserialize<MarketOrder>(json);
                        if (order != null) orders.Add(order);
                    }
                    catch { }
                }
            }
            else if (data is object[] objArray)
            {
                foreach (var obj in objArray)
                {
                    try
                    {
                        var json = obj?.ToString();
                        if (!string.IsNullOrEmpty(json))
                        {
                            var order = System.Text.Json.JsonSerializer.Deserialize<MarketOrder>(json);
                            if (order != null) orders.Add(order);
                        }
                    }
                    catch { }
                }
            }
        }
        catch (Exception ex)
        {
            Log($"   ⚠ Erreur parsing: {ex.Message}");
        }
        
        return orders;
    }
    
    private void ProcessMarketOrders(List<MarketOrder> orders)
    {
        foreach (var order in orders)
        {
            if (string.IsNullOrEmpty(order.ItemTypeId)) continue;
            
            var itemId = order.ItemTypeId;
            var isComponent = itemId.Contains("RUNE") || itemId.Contains("SOUL") || itemId.Contains("RELIC");
            
            if (isComponent)
            {
                // Update components
                var existing = Components.FirstOrDefault(c => c.ItemId == itemId);
                if (existing != null)
                {
                    // For components, we want to see the total available quantity
                    // Note: The analyzer handles things more precisely, here we just show the min price
                    if (order.PriceSilver < existing.Price)
                    {
                        existing.Price = order.PriceSilver;
                    }
                    
                    // Recalculating approximate quantity (simplified for UI)
                    // In a real system we would synchronize properly, here we add up
                    existing.Quantity += order.Amount; 
                    existing.UpdatedAt = DateTime.Now.ToString("HH:mm:ss");
                }
                else
                {
                    Components.Add(new ComponentItem
                    {
                        ItemId = itemId,
                        Name = ItemDataManager.Instance.GetItemName(itemId),
                        Tier = ExtractTier(itemId),
                        Price = order.PriceSilver,
                        Quantity = order.Amount,
                        UpdatedAt = DateTime.Now.ToString("HH:mm:ss")
                    });
                }
            }
            else
            {
                // Update prices
                var key = $"{itemId}@{order.EnchantmentLevel}";
                var existing = _allPrices.FirstOrDefault(p => p.Key == key);
                if (existing != null)
                {
                    if (order.PriceSilver < existing.Price)
                    {
                        existing.Price = order.PriceSilver;
                        existing.Quantity = order.Amount;
                        existing.UpdatedAt = DateTime.Now.ToString("HH:mm:ss");
                    }
                }
                else
                    {
                        _allPrices.Add(new PriceItem
                        {
                            Key = key,
                            ItemId = itemId,
                            ItemName = ItemDataManager.Instance.GetItemName(itemId),
                            Tier = ExtractTier(itemId),
                            EnchantLevel = order.EnchantmentLevel,
                            Price = order.PriceSilver,
                            Quantity = order.Amount,
                            UpdatedAt = DateTime.Now.ToString("HH:mm:ss")
                        });
                }
            }
        }
        
        StatItemsScanned.Text = _allPrices.Count.ToString();
        UpdatePagedPrices();
    }

    private void UpdatePagedPrices()
    {
        var filter = FilterTextBox.Text?.ToLowerInvariant() ?? "";
        
        // Filter first
        var filteredSource = _allPrices;
        if (!string.IsNullOrEmpty(filter))
        {
            filteredSource = _allPrices.Where(p => 
                p.ItemName.ToLowerInvariant().Contains(filter) || 
                p.ItemId.ToLowerInvariant().Contains(filter)).ToList();
        }

        // Calculate pages
        var totalItems = filteredSource.Count;
        var totalPages = (int)Math.Ceiling(totalItems / (double)_itemsPerPage);
        if (totalPages < 1) totalPages = 1;
        
        if (_currentPage > totalPages) _currentPage = totalPages;
        if (_currentPage < 1) _currentPage = 1;
        
        // Extract current page
        var pagedItems = filteredSource
            .Skip((_currentPage - 1) * _itemsPerPage)
            .Take(_itemsPerPage)
            .ToList();
            
        // Update ObservableCollection
        Prices.Clear();
        foreach (var item in pagedItems)
        {
            Prices.Add(item);
        }
        
        // Update UI info
        PriceCountText.Text = $"{totalItems} prices recorded";
        PageInfoText.Text = $"Page {_currentPage}/{totalPages}";
    }

    private void NextPage_Click(object sender, RoutedEventArgs e)
    {
        _currentPage++;
        UpdatePagedPrices();
    }

    private void PrevPage_Click(object sender, RoutedEventArgs e)
    {
        if (_currentPage > 1)
        {
            _currentPage--;
            UpdatePagedPrices();
        }
    }
    
    private void OnOpportunityFound(ProfitOpportunity op)
    {
        Dispatcher.Invoke(() =>
        {
            _allOpportunities.Insert(0, new OpportunityItem
            {
                ItemName = FormatItemName(op.ItemId),
                FromLevel = op.FromLevel,
                ToLevel = op.ToLevel,
                TotalCost = op.BasePrice + op.TotalComponentCost,
                SellPrice = op.EnchantedPrice,
                Profit = op.Profit,
                ProfitPercent = op.ProfitPercent,
                IsMaterialLimited = op.IsMaterialLimited,
                DetectedAt = DateTime.Now.ToString("HH:mm:ss")
            });
            
            StatOpportunities.Text = _allOpportunities.Count.ToString();
            OpportunityCount.Text = _allOpportunities.Count.ToString();
            OpportunityBadge.Visibility = Visibility.Visible;
            
            Log($"💰 OPPORTUNITY: {ItemDataManager.Instance.GetItemName(op.ItemId)} .{op.FromLevel}→.{op.ToLevel} = {op.Profit:N0} silver");
            
            UpdatePagedOpportunities();
        });
    }
    
    private void UpdateStatus(bool connected, string text)
    {
        StatusText.Text = text;
        StatusBadge.Background = connected 
            ? (Brush)FindResource("SuccessBrush") 
            : (Brush)FindResource("ErrorBrush");
    }
    
    private void UpdateSessionTime()
    {
        var elapsed = DateTime.Now - _sessionStart;
        StatSession.Text = elapsed.ToString(@"hh\:mm\:ss");
    }
    
    private void Log(string message)
    {
        LogsTextBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}\n");
        LogsTextBox.ScrollToEnd();
    }
    
    private void PremiumCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_analyzer != null)
            _analyzer.IsPremium = PremiumCheck.IsChecked ?? false;
    }
    
    private void MinProfitTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (_analyzer != null && decimal.TryParse(MinProfitTextBox.Text, out var minProfit))
        {
            _analyzer.MinProfitThreshold = minProfit;
        }
    }
    
    private void ReanalyzeOpportunities_Click(object sender, RoutedEventArgs e)
    {
        if (_analyzer == null)
        {
            Log("⚠️ Analyzer not initialized. Start capture first.");
            return;
        }
        
        // Clear UI opportunities list
        _allOpportunities.Clear();
        StatOpportunities.Text = "0";
        OpportunityBadge.Visibility = Visibility.Collapsed;
        
        // Force reanalysis
        _analyzer.ClearAlerts();
        _analyzer.ForceReanalyze();
        
        // Display debug stats
        var stats = _analyzer.GetDebugStats();
        AnalyzerDebugText.Text = stats;
        Log($"🔄 Réanalyse forcée. {stats}");
        
        UpdatePagedOpportunities();
    }
    
    private void UpdatePagedOpportunities()
    {
        var filter = FilterTextBox.Text?.ToLowerInvariant() ?? "";
        
        // Filter first
        var filteredSource = _allOpportunities;
        if (!string.IsNullOrEmpty(filter))
        {
            filteredSource = _allOpportunities.Where(p => 
                p.ItemName.ToLowerInvariant().Contains(filter)).ToList();
        }

        // Calculate pages
        var totalItems = filteredSource.Count;
        var totalPages = (int)Math.Ceiling(totalItems / (double)_itemsPerPage);
        if (totalPages < 1) totalPages = 1;
        
        if (_currentOppPage > totalPages) _currentOppPage = totalPages;
        if (_currentOppPage < 1) _currentOppPage = 1;
        
        // Extract current page
        var pagedItems = filteredSource
            .Skip((_currentOppPage - 1) * _itemsPerPage)
            .Take(_itemsPerPage)
            .ToList();
            
        // Update ObservableCollection
        Opportunities.Clear();
        foreach (var item in pagedItems)
        {
            Opportunities.Add(item);
        }
        
        // Update UI info
        OppPageInfoText.Text = $"Page {_currentOppPage}/{totalPages}";
    }

    private void NextOppPage_Click(object sender, RoutedEventArgs e)
    {
        _currentOppPage++;
        UpdatePagedOpportunities();
    }

    private void PrevOppPage_Click(object sender, RoutedEventArgs e)
    {
        if (_currentOppPage > 1)
        {
            _currentOppPage--;
            UpdatePagedOpportunities();
        }
    }

    private void FilterTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        var filter = FilterTextBox.Text?.ToLowerInvariant() ?? "";
        
        // Apply filter to DataGrids
        // For Prices, we use our custom pagination logic
        _currentPage = 1; // Reset page on filter change
        UpdatePagedPrices();

        // For Opportunities
        _currentOppPage = 1;
        UpdatePagedOpportunities();

        // For Components (remains standard for now)
        ICollectionView componentsView = System.Windows.Data.CollectionViewSource.GetDefaultView(Components);
        if (componentsView != null)
        {
            componentsView.Filter = (obj) =>
            {
                if (string.IsNullOrEmpty(filter)) return true;
                var item = obj as ComponentItem;
                return item != null && (item.Name.ToLowerInvariant().Contains(filter) || item.ItemId.ToLowerInvariant().Contains(filter));
            };
        }
    }
    
    private void ClearOpportunities_Click(object sender, RoutedEventArgs e)
    {
        _allOpportunities.Clear();
        UpdatePagedOpportunities();
        StatOpportunities.Text = "0";
        OpportunityBadge.Visibility = Visibility.Collapsed;
    }
    
    protected override void OnClosing(CancelEventArgs e)
    {
        SaveSettings();
        StopCapture();
        _keyboardHook.Dispose();
        base.OnClosing(e);
    }

    private void AddItemToSelection_Click(object sender, RoutedEventArgs e)
    {
        if (ItemSelector.SelectedItem is ItemViewModel selected)
        {
            var itemsToAdd = new List<ItemViewModel>();

            if (selected.Name == "--- Add All ---")
            {
                var filtered = _allAutomationItems.AsEnumerable();
                if (SelectedMainCategory != "All")
                    filtered = filtered.Where(i => i.Category == SelectedMainCategory);
                if (SelectedSubCategory != "All")
                    filtered = filtered.Where(i => i.SubCategory == SelectedSubCategory);
                if (SelectedTier != "All" && SelectedTier != null)
                {
                    if (SelectedTier == "Default")
                        filtered = filtered.Where(i => i.Tier == 0);
                    else if (int.TryParse(SelectedTier.Substring(1), out var t))
                        filtered = filtered.Where(i => i.Tier == t);
                }

                itemsToAdd.AddRange(filtered);
            }
            else
            {
                itemsToAdd.Add(selected);
            }

            foreach (var item in itemsToAdd)
            {
                // Add base item
                if (!AutomationSelectedItems.Any(existing => existing.Name == item.Name))
                    AutomationSelectedItems.Add(new ItemViewModel { Name = item.Name, Category = item.Category, SubCategory = item.SubCategory, Tier = item.Tier });

                // Add selected enchantments
                if (Enchant1) 
                {
                    AddEnchanted(item, ".1");
                    if (IncludeComponents) AddComponent(item.Tier, "Rune");
                }
                if (Enchant2) 
                {
                    AddEnchanted(item, ".2");
                    if (IncludeComponents) AddComponent(item.Tier, "Soul");
                }
                if (Enchant3) 
                {
                    AddEnchanted(item, ".3");
                    if (IncludeComponents) AddComponent(item.Tier, "Relic");
                }
            }

            Log($"➕ Items added via selection");
        }
    }

    private void AddEnchanted(ItemViewModel baseItem, string suffix)
    {
        string enchantedName = baseItem.Name + " " + suffix;
        if (!AutomationSelectedItems.Any(existing => existing.Name == enchantedName))
        {
            AutomationSelectedItems.Add(new ItemViewModel 
            { 
                Name = enchantedName, 
                Category = baseItem.Category, 
                SubCategory = baseItem.SubCategory, 
                Tier = baseItem.Tier 
            });
        }
    }

    private void AddComponent(int tier, string type)
    {
        // Find component (e.g. "Runes" of tier X)
        // Note: In ItemDataManager we look for Categories "Materials" and Name containing type
        var component = _allAutomationItems.FirstOrDefault(i => 
            i.Category == "Materials" && 
            i.Tier == tier && 
            i.Name.Contains(type, StringComparison.OrdinalIgnoreCase));

        if (component != null)
        {
            if (!AutomationSelectedItems.Any(existing => existing.Name == component.Name))
            {
                AutomationSelectedItems.Add(new ItemViewModel 
                { 
                    Name = component.Name, 
                    Category = component.Category, 
                    SubCategory = component.SubCategory, 
                    Tier = component.Tier 
                });
            }
        }
    }

    private void RemoveItemFromSelection_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ItemViewModel item)
        {
            AutomationSelectedItems.Remove(item);
        }
    }

    private void ClearAutomationItems_Click(object sender, RoutedEventArgs e)
    {
        AutomationSelectedItems.Clear();
        Log("🗑 Search list cleared");
    }

    private async void RunAutomation_Click(object sender, RoutedEventArgs e)
    {
        if (_isAutomationRunning)
        {
            _automationCts?.Cancel();
            Log("🛑 Automation stop requested...");
            return;
        }

        if (CalibratedX == null || CalibratedY == null)
        {
            MessageBox.Show("Please calibrate mouse position first (Settings tab).", "Missing Calibration");
            return;
        }

        var selectedItems = AutomationSelectedItems.Select(i => i.Name).ToList();
        if (selectedItems.Count == 0)
        {
            MessageBox.Show("Please add at least one item to the list.", "Empty list");
            return;
        }

        _isAutomationRunning = true;
        _automationCts = new CancellationTokenSource();
        RunAutomationButton.Content = "🛑 Stop Script";
        RunAutomationButton.Background = (Brush)FindResource("ErrorBrush");

        try
        {
            await AutomateSearch(CalibratedX.Value, CalibratedY.Value, selectedItems, _automationCts.Token);
        }
        finally
        {
            _isAutomationRunning = false;
            _automationCts?.Dispose();
            _automationCts = null;
            
            Dispatcher.Invoke(() => {
                RunAutomationButton.Content = "🚀 Run Script";
                RunAutomationButton.Background = (Brush)FindResource("SuccessBrush");
            });
        }
    }

    private void UpdateCalibrationUI()
    {
        if (CalibratedX != null && CalibratedY != null)
        {
            CalibrationCoordsText.Text = $"X: {CalibratedX}, Y: {CalibratedY}";
            CalibrationCoordsText.Foreground = (Brush)FindResource("SuccessBrush");
            AutomationStatusText.Text = "✅ Mouse calibrated";
            AutomationStatusText.Foreground = (Brush)FindResource("SuccessBrush");
        }
    }

    private void OnGlobalKeyPressed(ConsoleKey key)
    {
        // Shortcut recording mode
        if (_recordingAction != null)
        {
            Dispatcher.Invoke(() =>
            {
                if (_recordingAction == "Calibration")
                {
                    _calibrationKey = key;
                    BtnBindCalibration.Content = key.ToString();
                }
                else if (_recordingAction == "StartSearch")
                {
                    _startSearchKey = key;
                    BtnBindStartSearch.Content = key.ToString();
                }
                else if (_recordingAction == "ToggleSniffer")
                {
                    _toggleSnifferKey = key;
                    BtnBindToggleSniffer.Content = key.ToString();
                }
                else if (_recordingAction == "Reanalyze")
                {
                    _reanalyzeKey = key;
                    BtnBindReanalyze.Content = key.ToString();
                }
                else if (_recordingAction == "Clear")
                {
                    _clearKey = key;
                    BtnBindClear.Content = key.ToString();
                }
                
                _recordingAction = null;
                Log($"✅ New shortcut defined: {key}");
            });
            return;
        }

        // Normal actions
        if (key == _calibrationKey)
        {
            Dispatcher.Invoke(() =>
            {
                var (mouseX, mouseY) = InputSimulator.GetMousePosition();
                CalibratedX = mouseX;
                CalibratedY = mouseY;
                Log($"🎯 Search position calibrated at: {CalibratedX}, {CalibratedY}");
            });
        }
        else if (_startSearchKey.HasValue && key == _startSearchKey.Value)
        {
            Dispatcher.Invoke(() =>
            {
                RunAutomation_Click(null!, null!);
            });
        }
        else if (_toggleSnifferKey.HasValue && key == _toggleSnifferKey.Value)
        {
            Dispatcher.Invoke(() =>
            {
                StartButton_Click(null!, null!);
            });
        }
        else if (_reanalyzeKey.HasValue && key == _reanalyzeKey.Value)
        {
            Dispatcher.Invoke(() =>
            {
                ReanalyzeOpportunities_Click(null!, null!);
            });
        }
        else if (_clearKey.HasValue && key == _clearKey.Value)
        {
            Dispatcher.Invoke(() =>
            {
                ClearOpportunities_Click(null!, null!);
            });
        }
    }

    private void BtnBind_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn)
        {
            _recordingAction = btn.Tag.ToString();
            btn.Content = "... Press ...";
            Log("⌨️ Waiting for key...");
        }
    }

    private async Task AutomateSearch(int x, int y, List<string> itemNames, CancellationToken ct)
    {
        try
        {
            Log($"🤖 Automation: {itemNames.Count} items");
            
            if (!InputSimulator.FocusAlbion())
            {
                Log("⚠️ Cannot bring Albion to foreground");
                return;
            }
            await Task.Delay(200, ct);

            double delaySeconds = 1.5;
            Dispatcher.Invoke(() => {
                if (double.TryParse(AutomationDelayTextBox.Text.Replace(",", "."), out var d))
                    delaySeconds = d;
            });
            
            foreach (var itemName in itemNames)
            {
                if (ct.IsCancellationRequested) break;

                Log($"🔍 Searching: {itemName}");

                InputSimulator.LeftClickAt(x, y);
                await Task.Delay(100, ct);
                
                InputSimulator.SendCtrlA();
                InputSimulator.SendBackspace();
                await Task.Delay(100, ct);
                
                InputSimulator.TypeText(itemName);
                await Task.Delay(100, ct);
                
                InputSimulator.SendEnter();
                
                await Task.Delay((int)(delaySeconds * 1000), ct); 
            }
            
            if (ct.IsCancellationRequested)
                Log($"🛑 Automation stopped");
        else
            Log("✅ Automation finished");
        }
        catch (OperationCanceledException)
        {
            Log("🛑 Automation stopped");
        }
        catch (Exception ex)
        {
            Log($"❌ Automation error: {ex.Message}");
        }
    }
    
    private static string FormatItemName(string itemId)
    {
        return ItemDataManager.Instance.GetItemName(itemId);
    }
    
    private static int ExtractTier(string itemId)
    {
        if (itemId.StartsWith("T") && itemId.Length > 1 && char.IsDigit(itemId[1]))
            return itemId[1] - '0';
        return 0;
    }

    private void SaveSettings()
    {
        try
        {
            var settings = new AppSettings
            {
                SavedItems = AutomationSelectedItems.Select(i => new SavedItem 
                { 
                    Name = i.Name, 
                    Category = i.Category, 
                    SubCategory = i.SubCategory, 
                    Tier = i.Tier 
                }).ToList(),
                
                Enchant1 = Enchant1,
                Enchant2 = Enchant2,
                Enchant3 = Enchant3,
                IncludeComponents = IncludeComponents,
                IsPremium = PremiumCheck.IsChecked ?? false,
                MinProfit = MinProfitTextBox.Text,
                
                CalibratedX = CalibratedX,
                CalibratedY = CalibratedY,
                
                CalibrationKey = _calibrationKey.ToString(),
                StartSearchKey = _startSearchKey?.ToString(),
                ToggleSnifferKey = _toggleSnifferKey?.ToString(),
                ReanalyzeKey = _reanalyzeKey?.ToString(),
                ClearKey = _clearKey?.ToString()
            };
            
            var json = System.Text.Json.JsonSerializer.Serialize(settings, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            System.IO.File.WriteAllText("settings.json", json);
            Log("💾 Settings saved.");
        }
        catch (Exception ex)
        {
            Log($"⚠️ Error saving settings: {ex.Message}");
        }
    }

    private void LoadSettings()
    {
        try
        {
            if (!System.IO.File.Exists("settings.json")) return;
            
            var json = System.IO.File.ReadAllText("settings.json");
            var settings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json);
            
            if (settings == null) return;
            
            // Restore Items
            AutomationSelectedItems.Clear();
            foreach (var item in settings.SavedItems)
            {
                AutomationSelectedItems.Add(new ItemViewModel
                {
                    Name = item.Name,
                    Category = item.Category,
                    SubCategory = item.SubCategory,
                    Tier = item.Tier
                });
            }
            
            // Restore Toggles
            Enchant1 = settings.Enchant1;
            Enchant2 = settings.Enchant2;
            Enchant3 = settings.Enchant3;
            IncludeComponents = settings.IncludeComponents;
            PremiumCheck.IsChecked = settings.IsPremium;
            MinProfitTextBox.Text = settings.MinProfit;
            
            // Restore Calibration
            CalibratedX = settings.CalibratedX;
            CalibratedY = settings.CalibratedY;
            if (CalibratedX != null && CalibratedY != null) UpdateCalibrationUI();
            
            // Restore Keys
            if (Enum.TryParse<ConsoleKey>(settings.CalibrationKey, out var k1)) { _calibrationKey = k1; BtnBindCalibration.Content = k1.ToString(); }
            if (Enum.TryParse<ConsoleKey>(settings.StartSearchKey, out var k2)) { _startSearchKey = k2; BtnBindStartSearch.Content = k2.ToString(); }
            if (Enum.TryParse<ConsoleKey>(settings.ToggleSnifferKey, out var k3)) { _toggleSnifferKey = k3; BtnBindToggleSniffer.Content = k3.ToString(); }
            if (Enum.TryParse<ConsoleKey>(settings.ReanalyzeKey, out var k4)) { _reanalyzeKey = k4; BtnBindReanalyze.Content = k4.ToString(); }
            if (Enum.TryParse<ConsoleKey>(settings.ClearKey, out var k5)) { _clearKey = k5; BtnBindClear.Content = k5.ToString(); }
            
            Log("📂 Settings loaded.");
        }
        catch (Exception ex)
        {
            Log($"⚠️ Error loading settings: {ex.Message}");
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

// ViewModels for DataGrids
public class PriceItem : INotifyPropertyChanged
{
    private decimal _price;
    private int _quantity;
    private string _updatedAt = "";
    
    public string Key { get; set; } = "";
    public string ItemId { get; set; } = "";
    public string ItemName { get; set; } = "";
    public int Tier { get; set; }
    public int EnchantLevel { get; set; }
    
    public decimal Price
    {
        get => _price;
        set { _price = value; OnPropertyChanged(); OnPropertyChanged(nameof(PriceFormatted)); }
    }
    
    public int Quantity
    {
        get => _quantity;
        set { _quantity = value; OnPropertyChanged(); }
    }
    
    public string UpdatedAt
    {
        get => _updatedAt;
        set { _updatedAt = value; OnPropertyChanged(); }
    }
    
    public string EnchantDisplay => EnchantLevel == 0 ? ".0" : $".{EnchantLevel}";
    public string PriceFormatted => Price.ToString("N0");
    
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class OpportunityItem
{
    public string ItemName { get; set; } = "";
    public int FromLevel { get; set; }
    public int ToLevel { get; set; }
    public decimal TotalCost { get; set; }
    public decimal SellPrice { get; set; }
    public decimal Profit { get; set; }
    public decimal ProfitPercent { get; set; }
    public bool IsMaterialLimited { get; set; }
    public string DetectedAt { get; set; } = "";
    
    public string EnchantDisplay => $".{FromLevel} → .{ToLevel}";
    public string WarningIcon => IsMaterialLimited ? "⚠️" : "";
    public Brush RowBackground => IsMaterialLimited ? new SolidColorBrush(Color.FromArgb(40, 220, 220, 170)) : Brushes.Transparent;
    public string TotalCostFormatted => TotalCost.ToString("N0");
    public string SellPriceFormatted => SellPrice.ToString("N0");
    public string ProfitFormatted => Profit.ToString("N0");
    public string ROI => $"{ProfitPercent:+0.0}%";
}

public class ComponentItem : INotifyPropertyChanged
{
    private decimal _price;
    private int _quantity;
    private string _updatedAt = "";
    
    public string ItemId { get; set; } = "";
    public string Name { get; set; } = "";
    public int Tier { get; set; }
    
    public decimal Price
    {
        get => _price;
        set 
        { 
            _price = value; 
            OnPropertyChanged(); 
            OnPropertyChanged(nameof(PriceFormatted)); 
            OnPropertyChanged(nameof(Price2H));
            OnPropertyChanged(nameof(Price1H));
            OnPropertyChanged(nameof(PriceArmor));
            OnPropertyChanged(nameof(PriceHelm));
            OnPropertyChanged(nameof(Price2HValue));
            OnPropertyChanged(nameof(Price1HValue));
            OnPropertyChanged(nameof(PriceArmorValue));
            OnPropertyChanged(nameof(PriceHelmValue));
        }
    }
    
    public decimal Price2HValue => Price * 384;
    public decimal Price1HValue => Price * 288;
    public decimal PriceArmorValue => Price * 192;
    public decimal PriceHelmValue => Price * 96;
    
    public int Quantity
    {
        get => _quantity;
        set { _quantity = value; OnPropertyChanged(); }
    }
    
    public string UpdatedAt
    {
        get => _updatedAt;
        set { _updatedAt = value; OnPropertyChanged(); }
    }
    
    public string PriceFormatted => Price.ToString("N0");
    
    // Costs per equipment type:
    // 2H weapons = 384, 1H weapons = 288, Armor/Bags = 192, Helm/Boots/Cape/Offhand = 96
    public string Price2H => (Price * 384).ToString("N0");
    public string Price1H => (Price * 288).ToString("N0");
    public string PriceArmor => (Price * 192).ToString("N0");
    public string PriceHelm => (Price * 96).ToString("N0");
    
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class ItemViewModel : INotifyPropertyChanged
{
    private bool _isSelected;
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string SubCategory { get; set; } = "";
    public int Tier { get; set; }

    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
