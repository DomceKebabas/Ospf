namespace ospf2;

abstract class Packet(string source, PacketKind kind)
{
    public string Source { get; } = source;
    public PacketKind Kind { get; } = kind;
}

class HelloPacket(string source) : Packet(source, PacketKind.Hello) { }

class LsaPacket(string origin, int seq, IReadOnlyDictionary<string, int> neighbors)
    : Packet(origin, PacketKind.Lsa)
{
    public string Origin      { get; } = origin;
    public int    SequenceNum { get; } = seq;
    public IReadOnlyDictionary<string, int> Neighbors { get; } = neighbors;
}