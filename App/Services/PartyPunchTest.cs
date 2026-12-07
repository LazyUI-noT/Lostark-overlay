using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Windows;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Net;

namespace GaugeOverlay.App.Services;

/// <summary><c>GaugeOverlay --party-punch-test</c>: a live check of hole punching through the deployed rendezvous Worker
/// (hole-punch.plan.md, phase 4). A host and a joiner in-process on different UDP ports: the host registers through STUN
/// and the Worker, the joiner pastes the rendezvous code (same public IP, so the LAN candidate connects). Then the port
/// taken case and the code dying with the session. Needs the internet. Writes logs\punch-test.txt beside the settings (per user,
/// GAUGE_DATA_DIR respected; replaced each run) and exits
/// with 0 (all passed) or 1. Logs no addresses or codes.</summary>
internal static class PartyPunchTest
{
    const int Port = 47812;

    public static void Run(Application app) =>
        Task.Run(Check).ContinueWith(t => app.Dispatcher.Invoke(() =>
        {
            var (ok, text) = t.Exception is { } ex ? (false, "FAILED\n" + ex) : t.Result;
            var dir = Path.Combine(Path.GetDirectoryName(SettingsStore.DefaultPath)!, "logs");
            Directory.CreateDirectory(dir);
            using (var file = new FileStream(Path.Combine(dir, "punch-test.txt"), FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(file, Encoding.UTF8)) writer.Write(text);
            app.Shutdown(ok ? 0 : 1);
        }));

    sealed class Node : IDisposable
    {
        public readonly DeviceIdentity Device = DeviceIdentity.Create();
        public readonly PartyService Service;
        public readonly ConcurrentQueue<string> Notices = new();
        public readonly ConcurrentQueue<string> DirectCodes = new();
        public Node()
        {
            Service = new PartyService(Device);
            Service.Notice += Notices.Enqueue;
            Service.DirectCodeNeeded += DirectCodes.Enqueue;
        }
        public void Dispose() { Service.Dispose(); Device.Dispose(); }
    }

    static async Task<(bool, string)> Check()
    {
        var log = new StringBuilder();
        bool all = true;
        void Result(string what, bool ok, string detail = "")
        {
            all &= ok;
            log.AppendLine($"{(ok ? "PASS" : "FAIL")}  {what}{(detail.Length > 0 ? "  — " + detail : "")}");
        }
        using var host = new Node();
        using var joiner = new Node();

        var sw = Stopwatch.StartNew();
        bool hosted = await host.Service.Host(Port, "호스트");
        var code = host.Service.Token;
        bool rendezvous = code is not null && JoinCode.TryParse(code, out var parsed) && Using(parsed, p => p.IsRendezvous);
        Result("host registers through STUN and the Worker", hosted && rendezvous && !host.Service.TokenIsDirect,
            $"{sw.ElapsedMilliseconds} ms; {host.Service.Status}; {string.Join(" | ", host.Notices)}");
        if (!rendezvous) return (false, log.ToString());

        sw.Restart();
        bool joined = await joiner.Service.Join(code!, "참가자");
        Result("joiner joins with the rendezvous code", joined, $"{sw.ElapsedMilliseconds} ms; {joiner.Service.Status}; {string.Join(" | ", joiner.Notices)}");
        bool roster = await Wait(() => host.Service.Status == "호스트 중 (2/8)" && joiner.Service.Status == "참가 중 (2/8)", TimeSpan.FromSeconds(2));
        Result("both see the party of two", roster, $"{host.Service.Status}, {joiner.Service.Status}");
        Result("no port-forward code asked for", host.DirectCodes.IsEmpty && !host.Notices.Contains(PartySession.JoinerUnreachable));

        joiner.Service.Leave();
        host.Service.Leave();
        await Task.Delay(1500);   // the host's DELETE reaches the Worker
        using var late = new Node();
        bool lateJoined = await late.Service.Join(code!, "늦은");
        Result("the code dies with the session (Worker: gone)", !lateJoined && late.Notices.Any(n => n.StartsWith("파티를 찾지 못함", StringComparison.Ordinal)),
            string.Join(" | ", late.Notices));

        using (var squatter = new UdpClient(new IPEndPoint(IPAddress.Any, Port)))
        {
            bool rehosted = await host.Service.Host(Port, "호스트");
            Result("port taken: still hosts by hole punching, says the port-forward code is unavailable",
                rehosted && !host.Service.TokenIsDirect && host.Notices.Any(n => n.Contains($"UDP {Port} 포트 사용 중", StringComparison.Ordinal)),
                $"{host.Service.Status}; {string.Join(" | ", host.Notices.TakeLast(1))}");
            if (rehosted && host.Service.Token is { } second)
            {
                bool joinedAgain = await joiner.Service.Join(second, "참가자");
                Result("joiner joins the port-0 host", joinedAgain, joiner.Service.Status ?? string.Join(" | ", joiner.Notices.TakeLast(1)));
            }
            joiner.Service.Leave();
            host.Service.Leave();
        }
        log.Insert(0, all ? "ALL PASSED\n" : "SOME FAILED\n");
        return (all, log.ToString());
    }

    static bool Using(JoinCode code, Func<JoinCode, bool> read)
    {
        using (code) return read(code);
    }

    static async Task<bool> Wait(Func<bool> condition, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.Elapsed > timeout) return false;
            await Task.Delay(10);
        }
        return true;
    }
}
