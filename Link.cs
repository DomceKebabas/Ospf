namespace ospf2;

class Link(Router a, int portA, Router b, int portB, int costMs)
{
    public Router RouterA { get; }      = a;
    public int    PortA   { get; }      = portA;
    public Router RouterB { get; }      = b;
    public int    PortB   { get; }      = portB;
    public int    CostMs  { get; set; } = costMs;

    public (Router router, int port) OtherEnd(Router from) =>
        from == RouterA ? (RouterB, PortB) : (RouterA, PortA);
}