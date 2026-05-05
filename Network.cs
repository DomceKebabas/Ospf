using System.Collections.Concurrent;

namespace ospf2;

class Network
{
    private readonly object _routerLock = new();
    private readonly object _linkLock   = new();
    private readonly List<Router> _routers = [];
    private readonly List<Link>   _links   = [];

    public BlockingCollection<(Router sender, int port, Packet pkt)> Medium { get; } = [];
    public bool Active = true;

    public bool AddRouter(string name)
    {
        lock (_routerLock)
        {
            if (_routers.Any(r => r.Name == name))
            {
                Console.WriteLine($"  [!] Router '{name}' already exists.");
                return false;
            }
            var r = new Router(name, this);
            new Thread(r.Run) { IsBackground = true }.Start();
            _routers.Add(r);
            return true;
        }
    }

    public bool RemoveRouter(string name)
    {
        Router? r;
        lock (_routerLock) r = _routers.FirstOrDefault(x => x.Name == name);
        if (r is null) { Console.WriteLine("  [!] Router not found."); return false; }

        lock (_linkLock)
        {
            foreach (var l in _links.Where(l => l.RouterA == r || l.RouterB == r).ToList())
                DetachLink(l);
        }

        r.Disabled = true;
        lock (_routerLock) _routers.Remove(r);
        return true;
    }

    public bool AddLink(string nameA, int portA, string nameB, int portB, int costMs)
    {
        Router? rA, rB;
        lock (_routerLock)
        {
            rA = _routers.FirstOrDefault(r => r.Name == nameA);
            rB = _routers.FirstOrDefault(r => r.Name == nameB);
        }

        if (rA is null) { Console.WriteLine($"  [!] Router '{nameA}' not found."); return false; }
        if (rB is null) { Console.WriteLine($"  [!] Router '{nameB}' not found."); return false; }

        lock (_linkLock)
        {
            if (rA.ActivePorts.Contains(portA)) { Console.WriteLine($"  [!] Port {portA} already in use."); return false; }
            if (rB.ActivePorts.Contains(portB)) { Console.WriteLine($"  [!] Port {portB} already in use."); return false; }

            var link = new Link(rA, portA, rB, portB, costMs);
            rA.ActivePorts.Add(portA);
            rB.ActivePorts.Add(portB);
            _links.Add(link);
        }
        return true;
    }

    public bool RemoveLink(string routerName, int port)
    {
        lock (_linkLock)
        {
            var link = _links.FirstOrDefault(l =>
                (l.RouterA.Name == routerName && l.PortA == port) ||
                (l.RouterB.Name == routerName && l.PortB == port));

            if (link is null) { Console.WriteLine("  [!] Link not found."); return false; }
            DetachLink(link);
            return true;
        }
    }

    public bool ChangeLink(string routerName, int port, int newCost)
    {
        lock (_linkLock)
        {
            var link = _links.FirstOrDefault(l =>
                (l.RouterA.Name == routerName && l.PortA == port) ||
                (l.RouterB.Name == routerName && l.PortB == port));

            if (link is null) { Console.WriteLine("  [!] Link not found."); return false; }
            link.CostMs = newCost;
            return true;
        }
    }

    // Returns the configured link cost, used in Hello processing instead of measuring timestamps
    public int GetLinkCost(Router from, string neighborName)
    {
        lock (_linkLock)
        {
            var link = _links.FirstOrDefault(l =>
                (l.RouterA == from && l.RouterB.Name == neighborName) ||
                (l.RouterB == from && l.RouterA.Name == neighborName));
            return link?.CostMs ?? int.MaxValue / 2;
        }
    }

    public Router?      FindRouter(string name) { lock (_routerLock) return _routers.FirstOrDefault(r => r.Name == name); }
    public List<Router> AllRouters()            { lock (_routerLock) return [.. _routers]; }
    public List<Link>   AllLinks()              { lock (_linkLock)   return [.. _links]; }

    public void Transmit(Router sender, int port, Packet pkt) => Medium.Add((sender, port, pkt));

    public void Monitor()
    {
        while (Active)
        {
            var (sender, port, pkt) = Medium.Take();
            Forward(sender, port, pkt);
        }
    }

    private void Forward(Router sender, int port, Packet pkt)
    {
        Link? link;
        lock (_linkLock)
        {
            link = _links.FirstOrDefault(l =>
                (l.RouterA == sender && l.PortA == port) ||
                (l.RouterB == sender && l.PortB == port));
        }

        if (link is null) return;

        var (target, _) = link.OtherEnd(sender);
        int delay = link.CostMs;

        Task.Run(async () =>
        {
            await Task.Delay(delay);
            if (!target.Disabled)
                target.Inbox.Add(pkt);
        });
    }

    private void DetachLink(Link l)
    {
        l.RouterA.ActivePorts.Remove(l.PortA);
        l.RouterB.ActivePorts.Remove(l.PortB);
        _links.Remove(l);
    }
}