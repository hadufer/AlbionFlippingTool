
// Photon protocol message types

public enum PhotonMessageType : byte
{
    OperationRequest = 2,
    OperationResponse = 3,
    Event = 4
}

// Event codes received from Albion server
public enum EventCode : byte
{
    Leave = 1,
    Join = 2,
    Move = 3,
    NewCharacter = 4,
    
    HealthUpdate = 6,
    RegenerationHealthChanged = 79,
    
    // Market events
    AuctionGetOffers = 83,
    AuctionGetRequests = 84,
    AuctionSellSpeculation = 85,
    AuctionBuySpeculation = 86,
    
    InventoryItemChanged = 17,
    ChatMessage = 21
}

// Operation codes for market requests/responses
// 69, 70, 75 are the ones we sniff for prices
public enum OperationCode : byte
{
    Ping = 0,
    Join = 1,
    
    AuctionGetItemAverageStats = 68,
    AuctionGetOffers = 69,
    AuctionGetRequests = 70,
    AuctionBuyOffer = 71,
    AuctionAbortAuction = 72,
    AuctionModifyAuction = 73,
    AuctionCreateOffer = 74,
    AuctionCreateRequest = 75,
    AuctionSellRequest = 76,
    AuctionAbortRequest = 77,
    AuctionFetchFinishedAuctions = 78,
    AuctionGetLoadOutOffers = 79,
    
    GetClusterMapInfo = 102
}

// Photon serialization types (ASCII char = byte value)
public enum PhotonType : byte
{
    Null = 42,           // '*'
    Dictionary = 68,     // 'D'
    StringArray = 97,    // 'a'
    Byte = 98,           // 'b'
    Double = 100,        // 'd'
    EventData = 101,     // 'e'
    Float = 102,         // 'f'
    Integer = 105,       // 'i'
    Short = 107,         // 'k'
    Long = 108,          // 'l'
    IntegerArray = 110,  // 'n'
    Boolean = 111,       // 'o'
    OperationResponse = 112,  // 'p'
    OperationRequest = 113,   // 'q'
    String = 115,        // 's'
    ByteArray = 120,     // 'x'
    Array = 121,         // 'y'
    ObjectArray = 122    // 'z'
}
