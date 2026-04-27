using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;

namespace IpConfig;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (!Options.TryParse(args, out var opts, out var exitCode))
            return exitCode;

        var view = BuildView(NetworkInterface.GetAllNetworkInterfaces(), opts);

        if (opts.Json)
            WriteJson(view, opts);
        else
            WriteText(view, opts);

        return 0;
    }

    private static List<InterfaceView> BuildView(NetworkInterface[] interfaces, Options opts)
    {
        var result = new List<InterfaceView>();

        foreach (var ni in interfaces)
        {
            var isUp = ni.OperationalStatus == OperationalStatus.Up;
            if (!isUp && !opts.IncludeDown)
                continue;

            var isLoopbackInterface = ni.NetworkInterfaceType == NetworkInterfaceType.Loopback;
            if (isLoopbackInterface && !opts.IncludeLoopback)
                continue;

            var props = ni.GetIPProperties();

            var addresses = new List<string>();
            foreach (var ua in props.UnicastAddresses)
            {
                var ip = ua.Address;
                if (ip.AddressFamily == AddressFamily.InterNetworkV6 && !opts.IncludeIPv6)
                    continue;
                if (IPAddress.IsLoopback(ip) && !opts.IncludeLoopback)
                    continue;
                addresses.Add(ip.ToString());
            }

            if (addresses.Count == 0)
                continue;

            var gateways = new List<string>();
            if (opts.ShowGateways)
            {
                foreach (var gw in props.GatewayAddresses)
                {
                    var ip = gw.Address;
                    if (ip.AddressFamily == AddressFamily.InterNetworkV6 && !opts.IncludeIPv6)
                        continue;
                    if (ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any))
                        continue;
                    gateways.Add(ip.ToString());
                }
            }

            string? dnsSuffix = null;
            if (opts.ShowDnsSuffix && !string.IsNullOrEmpty(props.DnsSuffix))
                dnsSuffix = props.DnsSuffix;

            result.Add(new InterfaceView(
                Name: ni.Name,
                Description: ni.Description,
                Status: ni.OperationalStatus.ToString(),
                Addresses: addresses,
                Gateways: gateways,
                DnsSuffix: dnsSuffix));
        }

        return result;
    }

    private static void WriteText(List<InterfaceView> view, Options opts)
    {
        if (view.Count == 0)
        {
            Console.Error.WriteLine("(no interfaces match the current filters; try --all)");
            return;
        }

        var first = true;
        foreach (var i in view)
        {
            if (!first) Console.WriteLine();
            first = false;

            var header = string.Equals(i.Name, i.Description, StringComparison.Ordinal)
                ? $"{i.Name} [{i.Status}]"
                : $"{i.Name} ({i.Description}) [{i.Status}]";
            Console.WriteLine(header);
            foreach (var a in i.Addresses)
                Console.WriteLine($"    {a}");

            if (opts.ShowGateways)
            {
                if (i.Gateways.Count == 0)
                    Console.WriteLine("    Gateway: (none)");
                else
                    foreach (var g in i.Gateways)
                        Console.WriteLine($"    Gateway: {g}");
            }

            if (opts.ShowDnsSuffix)
                Console.WriteLine($"    DNS Suffix: {i.DnsSuffix ?? "(none)"}");
        }
    }

    private static void WriteJson(List<InterfaceView> view, Options opts)
    {
        using var stream = Console.OpenStandardOutput();
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });

        writer.WriteStartArray();
        foreach (var i in view)
        {
            writer.WriteStartObject();
            writer.WriteString("name", i.Name);
            writer.WriteString("description", i.Description);
            writer.WriteString("status", i.Status);

            writer.WriteStartArray("addresses");
            foreach (var a in i.Addresses) writer.WriteStringValue(a);
            writer.WriteEndArray();

            if (opts.ShowGateways)
            {
                writer.WriteStartArray("gateways");
                foreach (var g in i.Gateways) writer.WriteStringValue(g);
                writer.WriteEndArray();
            }

            if (opts.ShowDnsSuffix)
            {
                if (i.DnsSuffix is null)
                    writer.WriteNull("dnsSuffix");
                else
                    writer.WriteString("dnsSuffix", i.DnsSuffix);
            }

            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.Flush();
        Console.WriteLine();
    }
}

internal sealed record InterfaceView(
    string Name,
    string Description,
    string Status,
    List<string> Addresses,
    List<string> Gateways,
    string? DnsSuffix);

internal sealed class Options
{
    public bool IncludeDown { get; private set; }
    public bool IncludeLoopback { get; private set; }
    public bool IncludeIPv6 { get; private set; }
    public bool ShowGateways { get; private set; }
    public bool ShowDnsSuffix { get; private set; }
    public bool Json { get; private set; }

    public static bool TryParse(string[] args, out Options opts, out int exitCode)
    {
        opts = new Options();
        exitCode = 0;

        foreach (var raw in args)
        {
            // Long form (--foo) and bare "-" go through ApplyToken as-is.
            // Short stacked form (-dl6gs) gets split into individual -d -l -6 -g -s tokens.
            if (raw.Length > 2 && raw[0] == '-' && raw[1] != '-')
            {
                foreach (var ch in raw.AsSpan(1))
                {
                    if (!ApplyToken(opts, "-" + ch, out exitCode))
                        return false;
                }
                continue;
            }

            if (!ApplyToken(opts, raw, out exitCode))
                return false;
        }

        return true;
    }

    private static bool ApplyToken(Options opts, string a, out int exitCode)
    {
        exitCode = 0;
        switch (a)
        {
            case "-h":
            case "--help":
                PrintHelp();
                exitCode = 0;
                return false;

            case "-d":
            case "--down":
                opts.IncludeDown = true; return true;

            case "-l":
            case "--loopback":
                opts.IncludeLoopback = true; return true;

            case "-6":
            case "--ipv6":
                opts.IncludeIPv6 = true; return true;

            case "-g":
            case "--gateways":
                opts.ShowGateways = true; return true;

            case "-s":
            case "--dns-suffix":
                opts.ShowDnsSuffix = true; return true;

            case "-a":
            case "--all":
                opts.IncludeDown = true;
                opts.IncludeLoopback = true;
                opts.IncludeIPv6 = true;
                opts.ShowGateways = true;
                opts.ShowDnsSuffix = true;
                return true;

            case "-j":
            case "--json":
                opts.Json = true; return true;

            default:
                Console.Error.WriteLine($"ipconfig: unknown option '{a}'");
                Console.Error.WriteLine("Try 'ipconfig --help' for usage.");
                exitCode = 2;
                return false;
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine(
            """
            ipconfig - print this machine's IP addresses

            Usage: ipconfig [options]

            By default only IPv4 unicast addresses on up, non-loopback interfaces
            are shown. Default gateways and DNS suffixes are hidden. Use the flags
            below to widen the output, or --all to enable everything.

            Options:
              -d, --down          include down/inactive interfaces
              -l, --loopback      include loopback addresses (127.0.0.1, ::1)
              -6, --ipv6          include IPv6 addresses
              -g, --gateways      show default gateways
              -s, --dns-suffix    show connection-specific DNS suffix
              -a, --all           shorthand for -dl6gs
              -j, --json          machine-readable JSON output
              -h, --help          show this help
            """);
    }
}
