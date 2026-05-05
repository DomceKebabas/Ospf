namespace ospf2;

public static class Config
{
    public const int HelloIntervalSec      = 5;
    public const int DeadIntervalSec       = 15;
    public const int LsaRefreshIntervalSec = 30;
    public const int PollingMs             = 200;
    public const int MaxSeqNum             = 65535;
}

public enum PacketKind { Hello, Lsa }