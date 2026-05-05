namespace ospf2;

enum CliMode { Base, Router, Link }

class Program
{
    static void Main()
    {
        var net = new Network();
        new Thread(net.Monitor) { IsBackground = true }.Start();

        net.AddRouter("A");
        net.AddRouter("B");
        net.AddRouter("C");
        net.AddRouter("D");
        net.AddRouter("E");

        net.AddLink("A", 1, "B", 1, 100);
        net.AddLink("A", 2, "C", 1, 100);
        net.AddLink("B", 2, "C", 2, 500);
        net.AddLink("D", 1, "E", 1, 200);

        Console.WriteLine("OSPF simulation started. Type 'help' for a list of commands.");

        var mode      = CliMode.Base;
        string? rName = null;

        while (true)
        {
            Console.Write(mode switch
            {
                CliMode.Router => $"{rName}>",
                CliMode.Link   => "link>",
                _              => ">"
            });

            var line = Console.ReadLine()?.Trim() ?? "";
            if (line == "") continue;

            var args = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var cmd  = args[0].ToLower();

            if (cmd == "help") { PrintHelp(); continue; }

            switch (mode)
            {
                case CliMode.Base:   mode = HandleBase(args, cmd, net, ref rName, mode);   break;
                case CliMode.Router: mode = HandleRouter(args, cmd, net, ref rName, mode); break;
                case CliMode.Link:   mode = HandleLink(args, cmd, net, mode);              break;
            }
        }
    }

    static CliMode HandleBase(string[] args, string cmd, Network net, ref string? rName, CliMode mode)
    {
        switch (cmd)
        {
            case "show" when Arg(args, 1) == "routers":
                Console.WriteLine($"\n{"Name",-14} {"Status"}");
                Console.WriteLine(new string('-', 26));
                foreach (var r in net.AllRouters())
                    Console.WriteLine($"{r.Name,-14} {(r.Disabled ? "Disabled" : "Active")}");
                Console.WriteLine();
                break;

            case "show" when Arg(args, 1) == "links":
                Console.WriteLine($"\n{"R1",-6} {"P1",-5} {"R2",-6} {"P2",-5} {"Cost (ms)"}");
                Console.WriteLine(new string('-', 36));
                foreach (var l in net.AllLinks())
                    Console.WriteLine($"{l.RouterA.Name,-6} {l.PortA,-5} {l.RouterB.Name,-6} {l.PortB,-5} {l.CostMs}");
                Console.WriteLine();
                break;

            case "conf":
                if (args.Length < 2) { Console.WriteLine("  Usage: conf <name>"); break; }
                rName = args[1];
                if (net.FindRouter(rName) is null)
                {
                    Console.WriteLine($"  Router '{rName}' not found - creating.");
                    net.AddRouter(rName);
                }
                return CliMode.Router;

            case "link":
                return CliMode.Link;

            case "quit":
            case "exit":
                net.Active = false;
                foreach (var r in net.AllRouters()) r.Disabled = true;
                Environment.Exit(0);
                break;

            default:
                Console.WriteLine("  Unknown command. Type 'help'.");
                break;
        }
        return mode;
    }

    static CliMode HandleRouter(string[] args, string cmd, Network net, ref string? rName, CliMode mode)
    {
        var router = net.FindRouter(rName!);
        if (router is null)
        {
            Console.WriteLine("  Router not found.");
            rName = null;
            return CliMode.Base;
        }

        switch (cmd)
        {
            case "show" when Arg(args, 1) == "neighbors":
                Console.WriteLine($"\n{"Neighbor",-14} {"Cost (ms)",-12} {"Last seen"}");
                Console.WriteLine(new string('-', 46));
                foreach (var (nb, info) in router.Neighbors)
                    Console.WriteLine($"{nb,-14} {info.CostMs,-12} {info.LastSeen:HH:mm:ss}");
                Console.WriteLine();
                break;

            case "show" when Arg(args, 1) == "routes":
                Console.WriteLine($"\n{"Destination",-14} {"Next hop",-14} {"Cost (ms)"}");
                Console.WriteLine(new string('-', 42));
                foreach (var (dest, entry) in router.Routes)
                    Console.WriteLine($"{dest,-14} {entry.NextHop,-14} {entry.TotalCostMs}");
                Console.WriteLine();
                break;

            case "show" when Arg(args, 1) == "logs":
                Console.WriteLine();
                foreach (var log in router.Logs) Console.WriteLine(log);
                Console.WriteLine();
                break;

            case "shutdown":
                router.Disabled = true;
                Console.WriteLine($"  Router {rName} disabled.");
                break;

            case "no" when Arg(args, 1) == "shutdown":
                router.Disabled = false;
                new Thread(router.Run) { IsBackground = true }.Start();
                Console.WriteLine($"  Router {rName} started.");
                break;

            case "delete":
                net.RemoveRouter(rName!);
                Console.WriteLine($"  Router {rName} deleted.");
                rName = null;
                return CliMode.Base;

            case "exit":
                rName = null;
                return CliMode.Base;

            default:
                Console.WriteLine("  Unknown command. Type 'help'.");
                break;
        }
        return mode;
    }

    static CliMode HandleLink(string[] args, string cmd, Network net, CliMode mode)
    {
        switch (cmd)
        {
            case "add":
                if (args.Length < 4) { Console.WriteLine("  Usage: add R1:P1 R2:P2 cost"); break; }
                if (TryParse(args[1], out var n1, out var p1) &&
                    TryParse(args[2], out var n2, out var p2) &&
                    int.TryParse(args[3], out var cost))
                {
                    if (net.AddLink(n1, p1, n2, p2, cost)) Console.WriteLine("  Link added.");
                }
                else Console.WriteLine("  Invalid format. Use RouterName:Port");
                break;

            case "delete":
                if (args.Length < 2) { Console.WriteLine("  Usage: delete R1:P1"); break; }
                if (TryParse(args[1], out var dn, out var dp))
                { if (net.RemoveLink(dn, dp)) Console.WriteLine("  Link removed."); }
                else Console.WriteLine("  Invalid format.");
                break;

            case "change":
                if (args.Length < 3) { Console.WriteLine("  Usage: change R1:P1 new_cost"); break; }
                if (TryParse(args[1], out var cn, out var cp) && int.TryParse(args[2], out var nc))
                { if (net.ChangeLink(cn, cp, nc)) Console.WriteLine("  Link cost updated."); }
                else Console.WriteLine("  Invalid format.");
                break;

            case "exit":
                return CliMode.Base;

            default:
                Console.WriteLine("  Unknown command. Type 'help'.");
                break;
        }
        return mode;
    }

    static string? Arg(string[] args, int i) => i < args.Length ? args[i].ToLower() : null;

    static bool TryParse(string s, out string name, out int port)
    {
        name = ""; port = 0;
        var parts = s.Split(':');
        if (parts.Length != 2) return false;
        name = parts[0];
        return int.TryParse(parts[1], out port);
    }

    static void PrintHelp()
    {
        Console.WriteLine(@"
Base mode:
  show routers          - list all routers
  show links            - list all links
  conf <name>           - enter router config mode
  link                  - enter link mode
  quit | exit           - exit the program

Router mode:
  show neighbors        - list neighbors
  show routes           - show routing table
  show logs             - show event log
  shutdown              - disable the router
  no shutdown           - enable the router
  delete                - remove router from network
  exit                  - return to base mode

Link mode:
  add R1:P1 R2:P2 cost  - add a link
  delete R1:P1          - remove a link
  change R1:P1 cost     - update link cost
  exit                  - return to base mode");
    }
}