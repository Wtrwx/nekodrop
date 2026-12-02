// SPDX-License-Identifier: GPL-2.0-only
using System.Text.Json.Nodes;

namespace NekoDrop.SingBoxCompat;

static class ConfigSelfTest
{
    const string Source = """
        {
          // A typical IPv4-only strict Windows TUN profile, with JSONC syntax.
          "inbounds": [{"type":"tun","tag":"tun-in","address":"172.19.0.1/30",
            "auto_route":true,"strict_route":true,"dns_mode":"hijack","stack":"mixed",
            "route_exclude_address":["10.20.0.0/16"],}],
          "outbounds":[{"type":"direct","tag":"direct"}],
          "dns":{"servers":[{"type":"local","tag":"local"}],"final":"local"},
          "route":{"auto_detect_interface":false,"default_interface":"Wi-Fi",
            "rules":[{"protocol":"dns","action":"hijack-dns"}],"final":"direct"},
          "experimental":{"clash_api":{"secret":"fixture-secret","external_controller":"127.0.0.1:9090"}}
        }
        """;

    internal static async Task<int> Run()
    {
        var failures = new List<string>();
        int checks = 0;
        void Check(bool good, string label) { checks++; if (!good) failures.Add(label); }
        void Reject(string json, string label)
        {
            try { SingBoxConfig.Prepare(json); Check(false, label); }
            catch (InvalidDataException) { Check(true, label); }
        }
        JsonObject Read(string text) => JsonNode.Parse(text)!.AsObject();
        JsonObject Tun(JsonObject root, int index = 0) => root["inbounds"]![index]!.AsObject();
        string With(Action<JsonObject> edit)
        {
            var root = Read(SingBoxConfig.Prepare(Source).Json);
            edit(root);
            return root.ToJsonString();
        }

        var prepared = SingBoxConfig.Prepare(Source);
        var result = Read(prepared.Json);
        var tun = Tun(result);
        Check(tun["address"]!.AsArray().Count == 2, "strict IPv4-only TUN gained IPv6");
        Check(tun["address"]![0]!.GetValue<string>() == "172.19.0.1/30", "IPv4 address preserved");
        Check(tun["strict_route"]!.GetValue<bool>() && tun["dns_mode"]!.GetValue<string>() == "hijack", "strict routing and DNS protection preserved");
        Check(tun["stack"]!.GetValue<string>() == "mixed", "stack preserved");
        var excluded = tun["route_exclude_address"]!.AsArray().Select(n => n!.GetValue<string>()).ToArray();
        Check(SingBoxConfig.LocalRoutes.All(excluded.Contains) && excluded.Contains("10.20.0.0/16"), "local exclusions merged with existing exclusions");
        Check(result["route"]!["auto_detect_interface"]!.GetValue<bool>() && !result["route"]!.AsObject().ContainsKey("default_interface"), "automatic uplink selection replaces static default");
        Check(result["route"]!["rules"]![0]!["action"]!.GetValue<string>() == "hijack-dns" && result["route"]!["final"]!.GetValue<string>() == "direct", "routing rules preserved");
        Check(result["experimental"]!["clash_api"]!["secret"]!.GetValue<string>() == "fixture-secret", "opaque user settings preserved");
        Check(!string.Join('\n', prepared.Changes.Concat(prepared.Warnings)).Contains("fixture-secret"), "reports contain no credentials");
        Check(SingBoxConfig.Prepare(prepared.Json).Json == prepared.Json, "repeated preparation is idempotent");

        foreach (string name in new[] { "awdl0", "NEKODROP", "nekodrop-tap", "nekodrop-tap-backup" })
        {
            var conflicting = With(r => Tun(r)["interface_name"] = name);
            Check(Tun(Read(SingBoxConfig.Prepare(conflicting).Json))["interface_name"]!.GetValue<string>() == "sing-box-nekodrop", "reserved adapter name avoided: " + name);
        }
        var occupied = With(r =>
        {
            Tun(r)["interface_name"] = "awdl0";
            r["inbounds"]!.AsArray().Add(new JsonObject
            {
                ["type"] = "tun", ["interface_name"] = "SING-BOX-NEKODROP", ["auto_route"] = false, ["address"] = "fd42::1/126",
            });
        });
        Check(Tun(Read(SingBoxConfig.Prepare(occupied).Json))["interface_name"]!.GetValue<string>() == "sing-box-nekodrop-2", "replacement name avoids existing config interfaces");
        var normalName = With(r => Tun(r)["interface_name"] = "my-proxy-tun");
        Check(Tun(Read(SingBoxConfig.Prepare(normalName).Json))["interface_name"]!.GetValue<string>() == "my-proxy-tun", "unrelated adapter name preserved");

        var dual = With(r => Tun(r)["address"] = new JsonArray("172.19.0.1/30", "fd42::1/126"));
        Check(Tun(Read(SingBoxConfig.Prepare(dual).Json))["address"]!.ToJsonString() == Tun(Read(dual))["address"]!.ToJsonString(), "custom IPv6 address preserved");
        var relaxed = """{"inbounds":[{"type":"tun","auto_route":true,"address":"172.19.0.1/30","strict_route":false}]}""";
        var relaxedResult = Read(SingBoxConfig.Prepare(relaxed).Json);
        Check(Tun(relaxedResult)["address"]!.GetValue<string>() == "172.19.0.1/30" && !Tun(relaxedResult)["strict_route"]!.GetValue<bool>(), "non-strict IPv4-only TUN remains IPv4-only");
        Check(relaxedResult["route"]!["auto_detect_interface"]!.GetValue<bool>(), "missing route object created");
        var scalarExclusion = With(r => Tun(r)["route_exclude_address"] = "192.168.40.0/24");
        Check(Tun(Read(SingBoxConfig.Prepare(scalarExclusion).Json))["route_exclude_address"]![0]!.GetValue<string>() == "192.168.40.0/24", "scalar listable exclusions accepted");

        var multiple = With(r =>
        {
            Tun(r)["address"] = "172.19.0.1/30";
            r["inbounds"]!.AsArray().Add(new JsonObject
            {
                ["type"] = "tun", ["auto_route"] = true, ["strict_route"] = true, ["address"] = "172.20.0.1/30",
            });
            r["endpoints"] = new JsonArray(new JsonObject { ["type"] = "wireguard", ["address"] = new JsonArray("fd7a:6e65:6b6f:1::2/64") });
        });
        var multiResult = Read(SingBoxConfig.Prepare(multiple).Json);
        string first = Tun(multiResult)["address"]![1]!.GetValue<string>();
        string second = Tun(multiResult, 1)["address"]![1]!.GetValue<string>();
        Check(first != second && !first.Contains(":1::") && !second.Contains(":1::"), "ULA allocation avoids existing endpoint prefixes and other TUNs");

        var bindings = With(r =>
        {
            r["outbounds"]![0]!["bind_interface"] = "Wi-Fi";
            r["outbounds"]![0]!["inet4_bind_address"] = "192.168.1.9";
            r["dns"]!["servers"]![0]!["bind_interface"] = "Ethernet";
            r["endpoints"] = new JsonArray(new JsonObject { ["type"] = "wireguard", ["bind_interface"] = "Wi-Fi" });
        });
        var preserved = SingBoxConfig.Prepare(bindings);
        Check(preserved.Warnings.Count == 4 && Read(preserved.Json)["outbounds"]![0]!["bind_interface"]!.GetValue<string>() == "Wi-Fi", "explicit dialer bindings preserved and reported by default");
        var reset = SingBoxConfig.Prepare(bindings, resetBindings: true);
        var resetResult = Read(reset.Json);
        Check(reset.Warnings.Count == 0 && resetResult["outbounds"]![0]!["bind_interface"] is null &&
              resetResult["outbounds"]![0]!["inet4_bind_address"] is null &&
              resetResult["dns"]!["servers"]![0]!["bind_interface"] is null &&
              resetResult["endpoints"]![0]!["bind_interface"] is null, "opt-in reset covers outbound, endpoint and DNS dialers");
        Check(JsonNode.DeepEquals(result["dns"], Read(SingBoxConfig.Prepare(prepared.Json).Json)["dns"]) &&
              JsonNode.DeepEquals(result["outbounds"], Read(SingBoxConfig.Prepare(prepared.Json).Json)["outbounds"]), "DNS and outbounds unchanged without a reset");

        Reject("{}", "missing TUN rejected");
        Reject("[]", "non-object JSON rejected");
        Reject(With(r => Tun(r)["auto_route"] = false), "inactive automatic routing rejected");
        Reject(With(r => Tun(r)["address"] = new JsonArray()), "missing TUN address rejected");
        Reject(With(r => Tun(r)["address"] = "fd42::1/129"), "invalid prefix length rejected");
        Reject(With(r => Tun(r)["inet4_address"] = "172.19.0.1/30"), "legacy TUN fields rejected with migration hint");
        Reject(With(r => r["route"] = "invalid"), "malformed route rejected");

        string directory = Path.Combine(Path.GetTempPath(), "nekodrop-singbox-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string input = Path.Combine(directory, "source with spaces.json");
            string output = Path.Combine(directory, "prepared with spaces.json");
            await File.WriteAllTextAsync(input, Source);
            await Program.PrepareFile(input, output);
            Check(await File.ReadAllTextAsync(input) == Source && await File.ReadAllTextAsync(output) == prepared.Json, "file preparation preserves the original byte content");
            async Task FileReject(string destination, string label, string? core = null)
            {
                try { await Program.PrepareFile(input, destination, core: core); Check(false, label); }
                catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception) { Check(true, label); }
            }
            await FileReject(input, "input cannot be overwritten");
            await FileReject(output, "existing output cannot be overwritten");
            await FileReject(directory, "output directory cannot be overwritten");
            string checkedOutput = Path.Combine(directory, "checked.json");
            await FileReject(checkedOutput, "missing core fails before output is committed", Path.Combine(directory, "missing-core.exe"));
            Check(!File.Exists(checkedOutput) && !Directory.GetFiles(directory, "*.tmp").Any(), "failed core validation leaves no output or temporary config");
            Check(await File.ReadAllTextAsync(input) == Source && await File.ReadAllTextAsync(output) == prepared.Json, "rejected writes preserve both existing files");

            string invalidInput = Path.Combine(directory, "unsupported.json");
            string invalidOutput = Path.Combine(directory, "unsupported-output.json");
            await File.WriteAllTextAsync(invalidInput, """{"secret":"fixture-private-key"}""");
            var savedError = Console.Error;
            using var diagnostic = new StringWriter();
            int exit;
            try
            {
                Console.SetError(diagnostic);
                exit = await Program.Main([invalidInput, invalidOutput]);
            }
            finally { Console.SetError(savedError); }
            Check(exit == 1 && !File.Exists(invalidOutput), "unsupported CLI input returns a controlled failure without output");
            Check(diagnostic.ToString().Contains("No TUN") && !diagnostic.ToString().Contains("fixture-private-key"), "CLI validation diagnostic is actionable and does not echo config secrets");
        }
        finally { Directory.Delete(directory, recursive: true); }

        foreach (var failure in failures) Console.Error.WriteLine("FAIL: " + failure);
        Console.WriteLine($"sing-box coexistence: {checks - failures.Count}/{checks} checks passed.");
        return failures.Count == 0 ? 0 : 1;
    }
}
