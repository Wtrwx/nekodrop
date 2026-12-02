// SPDX-License-Identifier: GPL-2.0-only
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NekoDrop.SingBoxCompat;

sealed record PreparedConfig(string Json, IReadOnlyList<string> Changes, IReadOnlyList<string> Warnings);

static class SingBoxConfig
{
    // Exclude these at the OS routing layer. A sing-box "direct" outbound cannot
    // reconstruct the interface scope of an AWDL link-local connection.
    internal static readonly string[] LocalRoutes = ["169.254.0.0/16", "224.0.0.0/4", "fe80::/10", "ff00::/8"];
    static readonly string[] ReservedNames = ["awdl0", "nekodrop", "nekodrop-tap", "nekodrop-tap-backup"];
    static readonly string[] BindingFields = ["bind_interface", "inet4_bind_address", "inet6_bind_address"];

    internal static PreparedConfig Prepare(string source, bool resetBindings = false)
    {
        var root = JsonNode.Parse(source, documentOptions: new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
        }) as JsonObject ?? throw new InvalidDataException("The configuration must be a JSON object.");
        var inbounds = root["inbounds"] as JsonArray
            ?? throw new InvalidDataException("No TUN inbounds found.");
        var tunnels = inbounds.OfType<JsonObject>().Where(i =>
            i["type"]?.GetValue<string>() == "tun" && i["auto_route"]?.GetValue<bool>() == true).ToArray();
        if (tunnels.Length == 0)
            throw new InvalidDataException("No TUN inbound with auto_route enabled. This tool prepares Windows TUN configurations.");

        var changes = new List<string>();
        var warnings = new List<string>();
        var interfaceNames = inbounds.OfType<JsonObject>().Select(i => i["interface_name"]?.GetValue<string>())
            .Where(name => name is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Reserve existing TUN and endpoint prefixes before selecting a new ULA.
        var used = new List<(IPAddress Address, int Bits)>();
        foreach (var group in new[] { "inbounds", "endpoints" })
        if (root[group] is JsonArray entries)
        foreach (var entry in entries.OfType<JsonObject>())
        foreach (var address in Strings(entry["address"]))
            used.Add(Prefix(address));

        for (int index = 0; index < tunnels.Length; index++)
        {
            var tun = tunnels[index];
            if (tun["interface_name"]?.GetValue<string>() is { } name && ReservedNames.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                string replacement = "sing-box-nekodrop";
                for (int suffix = 2; interfaceNames.Contains(replacement); suffix++) replacement = $"sing-box-nekodrop-{suffix}";
                tun["interface_name"] = replacement;
                interfaceNames.Add(replacement);
                changes.Add($"TUN #{index + 1}: renamed to {replacement} to avoid nekodrop's adapter names.");
            }
            if (new[] { "inet4_address", "inet6_address", "inet4_route_address", "inet6_route_address",
                        "inet4_route_exclude_address", "inet6_route_exclude_address" }.Any(tun.ContainsKey))
                throw new InvalidDataException("Migrate legacy TUN address fields to address / route_address / route_exclude_address first (sing-box 1.12+).");
            var addresses = Strings(tun["address"]);
            if (addresses.Count == 0) throw new InvalidDataException("A TUN inbound has no address.");
            if (tun["strict_route"]?.GetValue<bool>() == true &&
                !addresses.Select(Prefix).Any(p => p.Address.AddressFamily == AddressFamily.InterNetworkV6))
            {
                // sing-tun's Windows strict_route blocks ALL IPv6 when Inet6Address
                // is empty, including awdl0. Route exclusions alone cannot fix that.
                string address = AllocateIpv6(used);
                addresses.Add(address);
                used.Add(Prefix(address));
                tun["address"] = Array(addresses);
                changes.Add($"TUN #{index + 1}: added {address}; retained strict_route and DNS settings.");
            }

            var excluded = Strings(tun["route_exclude_address"]);
            foreach (string prefix in LocalRoutes)
            if (!excluded.Contains(prefix, StringComparer.OrdinalIgnoreCase))
                excluded.Add(prefix);
            tun["route_exclude_address"] = Array(excluded);
            changes.Add($"TUN #{index + 1}: excluded link-local and multicast destinations from TUN routing.");
        }

        if (root["route"] is null) root["route"] = new JsonObject();
        var route = root["route"] as JsonObject
            ?? throw new InvalidDataException("route must be a JSON object.");
        route["auto_detect_interface"] = true;
        route.Remove("default_interface");
        changes.Add("Enabled route.auto_detect_interface and cleared route.default_interface to follow Windows Wi-Fi / nekodrop TAP / Ethernet.");

        foreach (var group in new[] { "outbounds", "endpoints" })
            InspectBindings(root[group] as JsonArray, group, resetBindings, changes, warnings);
        if (root["dns"] is JsonObject dns)
            InspectBindings(dns["servers"] as JsonArray, "dns.servers", resetBindings, changes, warnings);

        return new PreparedConfig(root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine,
            changes, warnings);
    }

    static void InspectBindings(JsonArray? entries, string group, bool reset, List<string> changes, List<string> warnings)
    {
        if (entries is null) return;
        for (int i = 0; i < entries.Count; i++)
        if (entries[i] is JsonObject entry)
        foreach (var field in BindingFields)
        if (entry[field] is not null && entry[field]!.GetValue<string>() is { Length: > 0 })
        {
            string location = $"{group}[{i}].{field}";
            if (reset)
            {
                entry.Remove(field);
                changes.Add($"Cleared {location} so this dialer follows the detected interface.");
            }
            else warnings.Add($"{location} overrides automatic interface selection. If it pins the old Wi-Fi adapter/address, rerun with --reset-bindings.");
        }
    }

    static List<string> Strings(JsonNode? value) => value switch
    {
        null => [],
        JsonValue scalar => [scalar.GetValue<string>()],
        JsonArray array => array.Select(n => n?.GetValue<string>()
            ?? throw new InvalidDataException("An address list contains null.")).ToList(),
        _ => throw new InvalidDataException("An address must be a string or a list of strings."),
    };

    static JsonArray Array(IEnumerable<string> values) => new(values.Select(s => (JsonNode?)JsonValue.Create(s)).ToArray());

    static (IPAddress Address, int Bits) Prefix(string value)
    {
        var parts = value.Split('/');
        if (parts.Length != 2 || !IPAddress.TryParse(parts[0], out var address) ||
            !int.TryParse(parts[1], out int bits) || bits < 0 || bits > address.GetAddressBytes().Length * 8)
            throw new InvalidDataException("An interface address is not a valid IP prefix.");
        return (address, bits);
    }

    static string AllocateIpv6(List<(IPAddress Address, int Bits)> used)
    {
        for (int subnet = 1; subnet <= ushort.MaxValue; subnet++)
        {
            string candidate = $"fd7a:6e65:6b6f:{subnet:x}::1/126";
            var prefix = Prefix(candidate);
            if (!used.Any(other => Overlap(prefix, other))) return candidate;
        }
        throw new InvalidDataException("No unused IPv6 TUN prefix available in fd7a:6e65:6b6f::/48; configure an IPv6 TUN address manually.");
    }

    static bool Overlap((IPAddress Address, int Bits) a, (IPAddress Address, int Bits) b)
    {
        if (a.Address.AddressFamily != b.Address.AddressFamily) return false;
        byte[] first = a.Address.GetAddressBytes(), second = b.Address.GetAddressBytes();
        int bits = Math.Min(a.Bits, b.Bits);
        for (int i = 0; bits > 0; i++, bits -= 8)
        {
            int mask = 0xff << Math.Max(0, 8 - bits);
            if ((first[i] & mask) != (second[i] & mask)) return false;
        }
        return true;
    }
}
