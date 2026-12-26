using System.Net;
using PokeCoop.Core.Net;

// Relais dédié : PokeCoop.Relay [port] [adresse]. Sans adresse, écoute partout ; 127.0.0.1 si un proxy tourne sur la même machine. À placer derrière un proxy HTTPS (Caddy, Nginx, Fly.io, Render...).
var port = args.Length > 0 ? int.Parse(args[0]) : int.TryParse(Environment.GetEnvironmentVariable("PORT"), out var p) ? p : 41800;
await using var relay = new RelayServer(args.Length > 1 ? IPAddress.Parse(args[1]) : IPAddress.Any, port, maxPerIp: 100000);
Console.WriteLine($"Relais PokeCoop sur le port {relay.Port}. Ctrl+C pour arrêter.");
var stop = new TaskCompletionSource(); Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.TrySetResult(); }; AppDomain.CurrentDomain.ProcessExit += (_, _) => stop.TrySetResult();
await stop.Task;
