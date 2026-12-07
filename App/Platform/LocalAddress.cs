using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using GaugeOverlay.Core.Net;

namespace GaugeOverlay.App.Platform;

/// <summary>This PC's LAN candidate for hole punching: the private IPv4 address of an interface that is up and has a
/// default gateway, with the party port (<see cref="Rendezvous.IsValidLocal"/> decides what counts).</summary>
public static class LocalAddress
{
    public static IPEndPoint? Find(int port)
    {
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var props = nic.GetIPProperties();
                if (!props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))) continue;
                foreach (var a in props.UnicastAddresses)
                    if (a.Address.AddressFamily == AddressFamily.InterNetwork && new IPEndPoint(a.Address, port) is var ep && Rendezvous.IsValidLocal(ep))
                        return ep;
            }
        }
        catch (NetworkInformationException) { }
        return null;
    }
}
