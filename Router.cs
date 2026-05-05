using System.Collections.Concurrent;

namespace ospf2;

record NeighborInfo(int CostMs, DateTime LastSeen);
record RouteEntry(string NextHop, int TotalCostMs);

class Router(string name, Network net)
{
    public  string  Name     { get; } = name;
    private readonly Network _net = net;

    public volatile bool Disabled = false;

    public HashSet<int> ActivePorts { get; } = [];
    public ConcurrentDictionary<string, NeighborInfo> Neighbors { get; } = new();
    public ConcurrentDictionary<string, RouteEntry>   Routes    { get; } = new();

    private readonly ConcurrentDictionary<string, Dictionary<string, int>> _topology  = new();
    private readonly ConcurrentDictionary<string, int>                     _latestSeq = new();

    public  BlockingCollection<Packet>  Inbox { get; } = [];
    private readonly ConcurrentQueue<string> _logs = new();
    public  IEnumerable<string> Logs => _logs;

    private int _ownSeq = 0;
    private readonly object _seqLock = new();
    private DateTime _nextHello;
    private DateTime _nextLsaRefresh;

    public void Run()
    {
        _nextHello      = DateTime.UtcNow;
        _nextLsaRefresh = DateTime.UtcNow;

        while (!Disabled)
        {
            if (Inbox.TryTake(out var pkt, Config.PollingMs))
                Handle(pkt);

            var now = DateTime.UtcNow;

            if (now >= _nextHello)
            {
                PurgeDeadNeighbors();
                SendHello();
                _nextHello = now.AddSeconds(Config.HelloIntervalSec);
            }

            if (now >= _nextLsaRefresh)
            {
                FloodLsa();
                _nextLsaRefresh = now.AddSeconds(Config.LsaRefreshIntervalSec);
            }
        }

        Log("Router stopped.");
    }

    private void SendHello()
    {
        var pkt = new HelloPacket(Name);
        foreach (var port in ActivePorts)
            Transmit(port, pkt);
    }

    private void FloodLsa()
    {
        int seq;
        lock (_seqLock)
        {
            _ownSeq = (_ownSeq % Config.MaxSeqNum) + 1;
            seq = _ownSeq;
        }

        var snapshot = Neighbors.ToDictionary(kv => kv.Key, kv => kv.Value.CostMs);
        var lsa = new LsaPacket(Name, seq, snapshot);

        foreach (var port in ActivePorts)
            Transmit(port, lsa);

        Log($"LSA seq={seq} flooded, neighbors=[{string.Join(", ", snapshot.Keys)}]");
    }

    private void Handle(Packet pkt)
    {
        switch (pkt)
        {
            case HelloPacket h: OnHello(h); break;
            case LsaPacket   l: OnLsa(l);   break;
        }
    }

    private void OnHello(HelloPacket pkt)
    {
        Log($"Hello from {pkt.Source}");

        int cost   = _net.GetLinkCost(this, pkt.Source);
        bool isNew = !Neighbors.ContainsKey(pkt.Source);
        Neighbors[pkt.Source] = new NeighborInfo(cost, DateTime.UtcNow);

        if (isNew)
        {
            Log($"New neighbor: {pkt.Source}");
            FloodLsa();
        }
    }

    private void OnLsa(LsaPacket pkt)
    {
        // Drop already-seen or outdated LSAs to prevent flooding loops
        if (_latestSeq.TryGetValue(pkt.Origin, out int old) && old >= pkt.SequenceNum)
            return;

        _latestSeq[pkt.Origin] = pkt.SequenceNum;
        _topology[pkt.Origin]  = new Dictionary<string, int>(pkt.Neighbors);

        Log($"LSA from {pkt.Origin} seq={pkt.SequenceNum}");

        ComputeRoutes();

        foreach (var port in ActivePorts)
            Transmit(port, pkt);
    }

    private void ComputeRoutes()
    {
        var dist     = new Dictionary<string, int>    { [Name] = 0 };
        var firstHop = new Dictionary<string, string>();

        var pq = new SortedSet<(int cost, string node)>(
            Comparer<(int cost, string node)>.Create((a, b) =>
                a.cost != b.cost
                    ? a.cost.CompareTo(b.cost)
                    : string.Compare(a.node, b.node, StringComparison.Ordinal)));

        pq.Add((0, Name));

        foreach (var (nb, info) in Neighbors)
        {
            dist[nb]     = info.CostMs;
            firstHop[nb] = nb;
            pq.Add((info.CostMs, nb));
        }

        while (pq.Count > 0)
        {
            var (costU, u) = pq.Min;
            pq.Remove(pq.Min);

            if (!_topology.TryGetValue(u, out var edges)) continue;

            foreach (var (v, edge) in edges)
            {
                if (v == Name) continue;

                int newCost = dist[u] + edge;
                if (!dist.TryGetValue(v, out int oldCost) || newCost < oldCost)
                {
                    if (dist.ContainsKey(v)) pq.Remove((oldCost, v));
                    dist[v]     = newCost;
                    firstHop[v] = u == Name ? v : firstHop[u];
                    pq.Add((newCost, v));
                }
            }
        }

        Routes.Clear();
        foreach (var (dest, cost) in dist)
        {
            if (dest == Name) continue;
            if (firstHop.TryGetValue(dest, out var hop))
                Routes[dest] = new RouteEntry(hop, cost);
        }
    }

    private void PurgeDeadNeighbors()
    {
        bool changed = false;
        foreach (var (nb, info) in Neighbors)
        {
            if ((DateTime.UtcNow - info.LastSeen).TotalSeconds > Config.DeadIntervalSec)
            {
                Neighbors.TryRemove(nb, out _);
                Log($"Neighbor {nb} timed out.");
                changed = true;
            }
        }
        if (changed) FloodLsa();
    }

    private void Transmit(int port, Packet pkt) => _net.Transmit(this, port, pkt);
    private void Log(string msg) => _logs.Enqueue($"[{DateTime.UtcNow:HH:mm:ss}] [{Name}] {msg}");
}