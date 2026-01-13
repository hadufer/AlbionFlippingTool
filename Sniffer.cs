using SharpPcap;
using PacketDotNet;

namespace AlbionSniffer;

/// <summary>
/// Configuration du sniffer Albion Online.
/// </summary>
public record SnifferConfig
{
    /// <summary>Ports UDP utilisés par Albion Online.</summary>
    public int[] Ports { get; init; } = [5056, 5055, 5057, 5058];
}

/// <summary>
/// Sniffer de paquets réseau pour Albion Online utilisant SharpPcap.
/// Utilise PhotonPackageParser pour le réassemblage automatique des fragments.
/// </summary>
public class PacketSniffer : IDisposable
{
    private readonly SnifferConfig _config;
    private readonly AlbionPhotonParser _parser;
    private ILiveDevice? _device;
    private bool _running;

    public PacketSniffer(SnifferConfig? config = null, bool debugMode = false)
    {
        _config = config ?? new SnifferConfig();
        _parser = new AlbionPhotonParser(debugMode);
        
        // Relier les événements du parser
        _parser.OnPacketReceived += (type, code, parameters) =>
        {
            PacketReceived?.Invoke(type, code, parameters);
        };
        
        _parser.OnMarketData += (opName, parameters) =>
        {
            MarketDataReceived?.Invoke(opName, parameters);
        };
        
        _parser.OnDebugMessage += msg => OnDebug?.Invoke(msg);
    }

    /// <summary>
    /// Événement déclenché pour chaque paquet Photon décodé (après réassemblage).
    /// </summary>
    public event Action<string, int, Dictionary<byte, object>>? PacketReceived;
    
    /// <summary>
    /// Événement déclenché spécifiquement pour les données du marché.
    /// </summary>
    public event Action<string, Dictionary<byte, object>>? MarketDataReceived;
    
    /// <summary>
    /// Événement de debug.
    /// </summary>
    public event Action<string>? OnDebug;

    /// <summary>
    /// Liste les interfaces réseau disponibles.
    /// </summary>
    public static IReadOnlyList<ILiveDevice> GetDevices()
    {
        return CaptureDeviceList.Instance;
    }

    /// <summary>
    /// Démarre la capture sur l'interface spécifiée.
    /// </summary>
    public void Start(int deviceIndex = 0, bool noFilter = false)
    {
        var devices = CaptureDeviceList.Instance;
        if (devices.Count == 0)
            throw new InvalidOperationException("Aucune interface réseau trouvée. Installe Npcap.");

        if (deviceIndex >= devices.Count)
            throw new ArgumentException($"Index {deviceIndex} invalide. {devices.Count} interfaces disponibles.");

        _device = devices[deviceIndex];
        
        _device.Open(DeviceModes.Promiscuous, 1000);
        
        if (noFilter)
        {
            OnDebug?.Invoke("[DEBUG] Mode sans filtre - capture de TOUS les paquets");
        }
        else
        {
            // Filtrer uniquement les ports Albion
            var portFilter = string.Join(" or ", _config.Ports.Select(p => $"port {p}"));
            _device.Filter = $"udp and ({portFilter})";
            OnDebug?.Invoke($"[DEBUG] Filtre actif: udp and ({portFilter})");
        }
        
        _device.OnPacketArrival += OnPacketArrival;

        _running = true;
        _device.StartCapture();
        OnDebug?.Invoke("[DEBUG] Capture démarrée avec PhotonPackageParser!");
    }

    /// <summary>
    /// Arrête la capture.
    /// </summary>
    public void Stop()
    {
        _running = false;
        _device?.StopCapture();
        _device?.Close();
    }

    private int _rawPacketCount = 0;

    private void OnPacketArrival(object sender, PacketCapture e)
    {
        _rawPacketCount++;
        if (_rawPacketCount % 100 == 1)
            OnDebug?.Invoke($"[DEBUG] Paquets bruts reçus: {_rawPacketCount}");
            
        if (!_running) return;

        try
        {
            var rawPacket = e.GetPacket();
            var packet = Packet.ParsePacket(rawPacket.LinkLayerType, rawPacket.Data);
            var udpPacket = packet.Extract<UdpPacket>();

            if (udpPacket is null)
            {
                OnDebug?.Invoke("[DEBUG] Paquet non-UDP reçu");
                return;
            }

            var srcPort = udpPacket.SourcePort;
            var dstPort = udpPacket.DestinationPort;
            var payloadLen = udpPacket.PayloadData?.Length ?? 0;
            
            // Ne logger que le trafic sur les ports Albion
            var isAlbionPort = _config.Ports.Contains(srcPort) || _config.Ports.Contains(dstPort);
            if (!isAlbionPort) return;
            
            OnDebug?.Invoke($"[ALBION] UDP {srcPort} -> {dstPort}, {payloadLen} bytes");

            if (udpPacket.PayloadData is not { Length: >= 2 } payload)
                return;
            
            // Envoyer le payload au parser PhotonPackageParser
            // Il gère automatiquement le réassemblage des fragments !
            _parser.ReceivePacket(payload);
        }
        catch (Exception ex)
        {
            OnDebug?.Invoke($"[DEBUG] Erreur: {ex.Message}");
        }
    }

    public void Dispose()
    {
        Stop();
        _device?.Dispose();
        GC.SuppressFinalize(this);
    }
}
