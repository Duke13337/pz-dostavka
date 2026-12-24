<#
.SYNOPSIS
    PROXY-protocol relay для Docker Desktop: публичный вход на порт 8081 с реальным IP клиента.

.DESCRIPTION
    На Docker Desktop (Windows/macOS) запрос к published-порту приходит в контейнер от шлюза
    Docker-сети, а не от клиента. Relay слушает LAN-порт 8081, запоминает реальный адрес клиента
    (RemoteEndPoint) и первым делом отправляет в nginx (127.0.0.1:8082) заголовок PROXY protocol v1:
        PROXY TCP4 <ip-клиента> <ip-хоста> <порт-клиента> <порт-хоста>\r\n
    nginx с real_ip_header proxy_protocol видит настоящий IP клиента, а приложение получает его
    в X-Forwarded-For от nginx. На Linux relay не нужен: docker-compose.yml публикует 8081:80 напрямую.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\relay.ps1
    powershell -ExecutionPolicy Bypass -File scripts\relay.ps1 -ListenPort 8081 -TargetPort 8082

.NOTES
    Для доступа с телефона в брандмауэре Windows нужно входящее правило для TCP 8081
    (скрипт добавит его сам, если запущен от имени администратора).
#>
param(
    [int]$ListenPort = 8081,
    [string]$TargetHost = '127.0.0.1',
    [int]$TargetPort = 8082,
    [string]$FirewallRuleName = 'Dostavka relay 8081'
)

$ErrorActionPreference = 'Stop'

# Правило брандмауэра, чтобы телефон в LAN мог достучаться до relay.
$principal = New-Object Security.Principal.WindowsPrincipal(
    [Security.Principal.WindowsIdentity]::GetCurrent())
if ($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    if (-not (Get-NetFirewallRule -DisplayName $FirewallRuleName -ErrorAction SilentlyContinue)) {
        New-NetFirewallRule -DisplayName $FirewallRuleName -Direction Inbound -Protocol TCP `
            -LocalPort $ListenPort -Action Allow -Profile Any | Out-Null
        Write-Host "Добавлено правило брандмауэра «$FirewallRuleName» (TCP $ListenPort, входящие)."
    }
}
else {
    Write-Host 'Скрипт запущен без прав администратора: правило брандмауэра не проверялось.' -ForegroundColor Yellow
    Write-Host 'Если телефон не подключается, разрешите входящий TCP 8081 в брандмауэре Windows.' -ForegroundColor Yellow
}

Add-Type -TypeDefinition @'
using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

public static class ProxygenRelay
{
    public static async Task RunAsync(int listenPort, string targetHost, int targetPort)
    {
        var listener = new TcpListener(IPAddress.Any, listenPort);
        listener.Start();
        Console.WriteLine("PROXY-relay: 0.0.0.0:" + listenPort + " -> " + targetHost + ":" + targetPort);
        Console.WriteLine("Остановить: Ctrl+C. Телефон открывает http://<LAN-IP этой машины>:" + listenPort + "/");
        try
        {
            while (true)
            {
                var client = await listener.AcceptTcpClientAsync();
                var ignoredTask = HandleAsync(client, targetHost, targetPort);
            }
        }
        finally
        {
            listener.Stop();
        }
    }

    private static async Task HandleAsync(TcpClient client, string targetHost, int targetPort)
    {
        try
        {
            using (client)
            {
                var remote = (IPEndPoint)client.Client.RemoteEndPoint;
                var local = (IPEndPoint)client.Client.LocalEndPoint;
                var address = remote.Address.IsIPv4MappedToIPv6 ? remote.Address.MapToIPv4() : remote.Address;
                var localAddress = local.Address.IsIPv4MappedToIPv6 ? local.Address.MapToIPv4() : local.Address;
                var family = address.AddressFamily == AddressFamily.InterNetwork ? "TCP4" : "TCP6";
                var header = Encoding.ASCII.GetBytes(
                    "PROXY " + family + " " + address + " " + localAddress + " " + remote.Port + " " + local.Port + "\r\n");

                using (var upstream = new TcpClient())
                {
                    await upstream.ConnectAsync(targetHost, targetPort);
                    var up = upstream.GetStream();
                    await up.WriteAsync(header, 0, header.Length);

                    var down = client.GetStream();
                    var clientToServer = down.CopyToAsync(up);
                    var serverToClient = up.CopyToAsync(down);
                    await Task.WhenAny(clientToServer, serverToClient, Task.Delay(TimeSpan.FromMinutes(5)));
                }
            }
        }
        catch
        {
            // Обрыв клиента или перезапуск nginx не должен ронять relay.
        }
    }
}
'@

[ProxygenRelay]::RunAsync($ListenPort, $TargetHost, $TargetPort).GetAwaiter().GetResult()
