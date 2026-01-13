using PhotonPackageParser;
using System.Text.Json;

namespace AlbionSniffer;

// Parses Photon packets from network traffic
// Inherits from PhotonParser which handles fragment reassembly
public class AlbionPhotonParser : PhotonParser
{
    public event Action<string, Dictionary<byte, object>>? OnMarketData;
    public event Action<string, int, Dictionary<byte, object>>? OnPacketReceived;
    public event Action<string>? OnDebugMessage;
    
    private bool _debugMode;
    
    public AlbionPhotonParser(bool debugMode = false)
    {
        _debugMode = debugMode;
    }
    
    // Called when server sends an event
    protected override void OnEvent(byte code, Dictionary<byte, object> parameters)
    {
        // Real event code is in param 252
        var eventCode = parameters.TryGetValue(252, out var val) ? Convert.ToInt32(val) : code;
        
        OnPacketReceived?.Invoke("Event", eventCode, parameters);
        
        if (_debugMode)
            OnDebugMessage?.Invoke($"[PhotonParser] Event code={eventCode}, params={parameters.Count}");
    }
    
    // Called when client sends a request
    protected override void OnRequest(byte operationCode, Dictionary<byte, object> parameters)
    {
        var opCode = parameters.TryGetValue(253, out var val) ? Convert.ToInt32(val) : operationCode;
        
        OnPacketReceived?.Invoke("Request", opCode, parameters);
        
        if (_debugMode)
            OnDebugMessage?.Invoke($"[PhotonParser] Request code={opCode}, params={parameters.Count}");
    }
    
    // Called when server responds - market prices are here
    protected override void OnResponse(byte operationCode, short returnCode, string debugMessage, Dictionary<byte, object> parameters)
    {
        var opCode = parameters.TryGetValue(253, out var val) ? Convert.ToInt32(val) : operationCode;
        
        OnPacketReceived?.Invoke("Response", opCode, parameters);
        
        if (_debugMode)
            OnDebugMessage?.Invoke($"[PhotonParser] Response code={opCode}, return={returnCode}, params={parameters.Count}");
        
        // Check if market response (codes 69, 70, 75)
        if (opCode == 69 || opCode == 70 || opCode == 75)
        {
            var opName = opCode switch
            {
                69 => "AuctionGetOffers",
                70 => "AuctionGetRequests",
                75 => "GetMarketOrders",
                _ => $"MarketOp_{opCode}"
            };
            OnMarketData?.Invoke(opName, parameters);
        }
    }
    
    // Entry point - raw UDP bytes go here
    public new void ReceivePacket(byte[] payload)
    {
        try
        {
            base.ReceivePacket(payload);
        }
        catch (Exception ex)
        {
            if (_debugMode)
                OnDebugMessage?.Invoke($"[PhotonParser] Error: {ex.Message}");
        }
    }
}
