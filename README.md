# Albion Online Market Analyzer

Network packet sniffer and market analyzer for Albion Online, built with C# (.NET 8) and WPF.

## Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download)
- [Npcap](https://nmap.org/npcap/)
- Albion Online

## Npcap Installation

1. Download Npcap: https://nmap.org/npcap/
2. Run the installer and check these options:
   - ✅ **Install Npcap in WinPcap API-compatible Mode** (required)
   - ✅ Support raw 802.11 traffic (optional)
3. Restart your PC after installation

## Project Setup

```powershell
# Clone the repository
git clone git@github.com:hadufer/AlbionFlippingTool.git
cd AlbionFlippingTool

# Restore and build
dotnet restore
dotnet build
```

## Usage

```powershell
# Run as Administrator (required for packet sniffing)
dotnet run
```

1. Select your network interface from the list.
2. Launch Albion Online.
3. Market data and opportunities will be displayed in real-time.

## Project Structure

- `MainWindow.xaml` / `MainWindow.xaml.cs`: Main UI and core logic.
- `Sniffer.cs`: Network capture using SharpPcap.
- `AlbionPhotonParser.cs`: Photon protocol decoder.
- `EnchantmentAnalyzer.cs`: Analysis logic for market opportunities.
- `ItemDataManager.cs`: Manages item names and data from `items.json`.
- `MarketData.cs`: Data models for market information.

## Warning

⚠️ Passive packet sniffing is generally tolerated by Albion Online as long as it does not modify the game client or provide an unfair advantage. Use at your own risk.
