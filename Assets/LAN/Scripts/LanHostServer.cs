#if !UNITY_WEBGL || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using UnityEngine;

/// <summary>
/// HTTP + WebSocket транспорт хоста. Раздаёт статику WebGL-клиента и принимает
/// WebSocket-подключения. Не знает об игре: входящие сообщения складываются в очередь,
/// которую читает LanHostRuntime в главном потоке.
/// </summary>
public class LanHostServer
{
    public struct Inbound
    {
        public int Id;
        public int Kind; // 0 — подключился, 1 — отключился, 2 — текст
        public string Text;
    }

    private const string WsGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly string webRoot;
    private readonly int requestedPort;
    private readonly int maxPortTries;

    private TcpListener listener;
    private Thread acceptThread;
    private volatile bool running;
    private volatile int port;
    private volatile string statusJson = "{}";
    private int nextClientId = 1;

    private readonly object inboundLock = new object();
    private readonly List<Inbound> inbound = new List<Inbound>();
    private readonly object clientsLock = new object();
    private readonly List<ClientConnection> clients = new List<ClientConnection>();

    public int Port => port;

    public int ClientCount
    {
        get
        {
            lock (clientsLock) return clients.Count;
        }
    }

    public LanHostServer(string webRoot, int port, int maxPortTries)
    {
        this.webRoot = Path.GetFullPath(webRoot);
        requestedPort = port;
        this.maxPortTries = Mathf.Max(1, maxPortTries);
    }

    public int Start()
    {
        for (int i = 0; i < maxPortTries; i++)
        {
            int candidate = requestedPort + i;
            try
            {
                TcpListener l = new TcpListener(IPAddress.Any, candidate);
                l.Start();
                listener = l;
                port = candidate;
                running = true;
                acceptThread = new Thread(AcceptLoop);
                acceptThread.IsBackground = true;
                acceptThread.Name = "LanAccept";
                acceptThread.Start();
                return port;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LAN] port " + candidate + " unavailable: " + e.Message);
            }
        }
        return 0;
    }

    public void Stop()
    {
        running = false;
        try { if (listener != null) listener.Stop(); } catch { }
        List<ClientConnection> copy;
        lock (clientsLock)
        {
            copy = new List<ClientConnection>(clients);
            clients.Clear();
        }
        for (int i = 0; i < copy.Count; i++) copy[i].Close();
    }

    public string GetConnectInfo()
    {
        string[] ips = GetLanIps().Split(new[] { " / " }, StringSplitOptions.None);
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < ips.Length; i++)
        {
            if (i > 0) sb.Append("   ");
            sb.Append("http://").Append(ips[i].Trim()).Append(':').Append(port);
        }
        return sb.ToString();
    }

    public void SetStatusJson(string json)
    {
        statusJson = json ?? "{}";
    }

    public void DrainInbound(List<Inbound> into)
    {
        lock (inboundLock)
        {
            if (inbound.Count == 0) return;
            into.AddRange(inbound);
            inbound.Clear();
        }
    }

    public void Broadcast(string text)
    {
        List<ClientConnection> copy;
        lock (clientsLock) copy = new List<ClientConnection>(clients);
        for (int i = 0; i < copy.Count; i++) copy[i].SendText(text);
    }

    public void SendTo(int id, string text)
    {
        List<ClientConnection> copy;
        lock (clientsLock) copy = new List<ClientConnection>(clients);
        for (int i = 0; i < copy.Count; i++)
        {
            if (copy[i].Id == id)
            {
                copy[i].SendText(text);
                return;
            }
        }
    }

    private void Enqueue(int id, int kind, string text)
    {
        lock (inboundLock)
        {
            inbound.Add(new Inbound { Id = id, Kind = kind, Text = text });
        }
    }

    private static string GetLanIps()
    {
        try
        {
            List<string> found = new List<string>();
            IPAddress[] addresses = Dns.GetHostAddresses(Dns.GetHostName());
            for (int i = 0; i < addresses.Length; i++)
            {
                IPAddress a = addresses[i];
                if (a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
                {
                    found.Add(a.ToString());
                }
            }
            if (found.Count > 0) return string.Join(" / ", found.ToArray());
        }
        catch (Exception e)
        {
            Debug.LogWarning("[LAN] GetHostAddresses failed: " + e.Message);
        }
        return "127.0.0.1";
    }

    private void AcceptLoop()
    {
        while (running)
        {
            TcpClient tcp;
            try
            {
                tcp = listener.AcceptTcpClient();
            }
            catch (Exception)
            {
                if (!running) break;
                continue;
            }
            try
            {
                tcp.NoDelay = true;
                tcp.ReceiveTimeout = 15000;
                tcp.SendTimeout = 2000;
                Thread t = new Thread(() => HandleTcpClient(tcp));
                t.IsBackground = true;
                t.Start();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LAN] accept client failed: " + e.Message);
                try { tcp.Close(); } catch { }
            }
        }
    }

    private void HandleTcpClient(TcpClient tcp)
    {
        NetworkStream stream = null;
        try
        {
            stream = tcp.GetStream();
            string headerText;
            if (!ReadHttpHeaders(stream, out headerText))
            {
                tcp.Close();
                return;
            }
            string[] lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0) { tcp.Close(); return; }
            string[] requestParts = lines[0].Split(' ');
            if (requestParts.Length < 2) { tcp.Close(); return; }
            string method = requestParts[0];
            string rawTarget = requestParts[1];
            Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i];
                int colon = line.IndexOf(':');
                if (colon <= 0) continue;
                headers[line.Substring(0, colon).Trim()] = line.Substring(colon + 1).Trim();
            }
            string path = rawTarget;
            int q = path.IndexOf('?');
            if (q >= 0) path = path.Substring(0, q);

            string upgrade;
            if (path == "/ws" && headers.TryGetValue("Upgrade", out upgrade) &&
                upgrade.IndexOf("websocket", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                HandleWebSocket(tcp, stream, headers);
                return;
            }

            if (path == "/status")
            {
                WriteHttpResponse(stream, 200, "OK", "application/json; charset=utf-8",
                    Encoding.UTF8.GetBytes(statusJson), method == "HEAD");
                tcp.Close();
                return;
            }

            ServeStatic(stream, path, method == "HEAD");
            tcp.Close();
        }
        catch (Exception e)
        {
            Debug.LogWarning("[LAN] connection error: " + e.Message);
            try { if (stream != null) stream.Close(); } catch { }
            try { tcp.Close(); } catch { }
        }
    }

    private static bool ReadHttpHeaders(NetworkStream stream, out string headers)
    {
        headers = null;
        byte[] buffer = new byte[4096];
        MemoryStream ms = new MemoryStream();
        int matched = 0;
        while (ms.Length < 65536)
        {
            int read;
            try { read = stream.Read(buffer, 0, buffer.Length); }
            catch { return false; }
            if (read <= 0) return false;
            for (int i = 0; i < read; i++)
            {
                byte b = buffer[i];
                ms.WriteByte(b);
                if (b == (byte)'\r')
                {
                    if (matched == 0 || matched == 2) matched++;
                    else matched = 1;
                }
                else if (b == (byte)'\n')
                {
                    if (matched == 1) matched = 2;
                    else if (matched == 3)
                    {
                        headers = Encoding.ASCII.GetString(ms.ToArray());
                        return true;
                    }
                    else matched = 0;
                }
                else matched = 0;
            }
        }
        return false;
    }

    private void ServeStatic(NetworkStream stream, string urlPath, bool headOnly)
    {
        string relative = urlPath;
        if (string.IsNullOrEmpty(relative) || relative == "/") relative = "/index.html";
        try { relative = Uri.UnescapeDataString(relative); } catch { }
        relative = relative.TrimStart('/').Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        string fullPath = Path.GetFullPath(Path.Combine(webRoot, relative));
        string rootPrefix = webRoot.EndsWith(Path.DirectorySeparatorChar.ToString()) ? webRoot : webRoot + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
        {
            WriteHttpResponse(stream, 403, "Forbidden", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Forbidden"), headOnly);
            return;
        }
        if (!File.Exists(fullPath))
        {
            WriteHttpResponse(stream, 404, "Not Found", "text/plain; charset=utf-8",
                Encoding.UTF8.GetBytes("Not found: " + urlPath), headOnly);
            return;
        }
        FileInfo fi = new FileInfo(fullPath);
        string header = "HTTP/1.1 200 OK\r\nContent-Type: " + GetMimeType(fullPath) +
                        "\r\nContent-Length: " + fi.Length.ToString(Inv) +
                        "\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
        byte[] headerBytes = Encoding.ASCII.GetBytes(header);
        stream.Write(headerBytes, 0, headerBytes.Length);
        if (!headOnly)
        {
            using (FileStream fs = File.OpenRead(fullPath))
            {
                fs.CopyTo(stream, 65536);
            }
        }
        stream.Flush();
    }

    private static void WriteHttpResponse(NetworkStream stream, int status, string reason, string contentType, byte[] body, bool headOnly)
    {
        StringBuilder sb = new StringBuilder();
        sb.Append("HTTP/1.1 ").Append(status).Append(' ').Append(reason).Append("\r\n");
        sb.Append("Content-Type: ").Append(contentType).Append("\r\n");
        sb.Append("Content-Length: ").Append(body.Length.ToString(Inv)).Append("\r\n");
        sb.Append("Cache-Control: no-store\r\n");
        sb.Append("Connection: close\r\n\r\n");
        byte[] header = Encoding.ASCII.GetBytes(sb.ToString());
        stream.Write(header, 0, header.Length);
        if (!headOnly && body.Length > 0) stream.Write(body, 0, body.Length);
        stream.Flush();
    }

    private static string GetMimeType(string path)
    {
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".html":
            case ".htm": return "text/html; charset=utf-8";
            case ".js": return "application/javascript; charset=utf-8";
            case ".wasm": return "application/wasm";
            case ".data": return "application/octet-stream";
            case ".css": return "text/css; charset=utf-8";
            case ".json": return "application/json; charset=utf-8";
            case ".png": return "image/png";
            case ".jpg":
            case ".jpeg": return "image/jpeg";
            case ".svg": return "image/svg+xml";
            case ".ico": return "image/x-icon";
            case ".txt": return "text/plain; charset=utf-8";
            default: return "application/octet-stream";
        }
    }

    private void HandleWebSocket(TcpClient tcp, NetworkStream stream, Dictionary<string, string> headers)
    {
        string key;
        if (!headers.TryGetValue("Sec-WebSocket-Key", out key))
        {
            WriteHttpResponse(stream, 400, "Bad Request", "text/plain; charset=utf-8",
                Encoding.UTF8.GetBytes("Missing Sec-WebSocket-Key"), false);
            tcp.Close();
            return;
        }
        string accept;
        using (SHA1 sha1 = SHA1.Create())
        {
            byte[] hash = sha1.ComputeHash(Encoding.ASCII.GetBytes(key.Trim() + WsGuid));
            accept = Convert.ToBase64String(hash);
        }
        string response = "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n";
        byte[] respBytes = Encoding.ASCII.GetBytes(response);
        stream.Write(respBytes, 0, respBytes.Length);
        stream.Flush();

        tcp.ReceiveTimeout = 0;
        int id;
        lock (clientsLock) { id = nextClientId++; }
        ClientConnection conn = new ClientConnection(tcp, stream, id);
        if (!conn.SendText("W|" + id))
        {
            conn.Close();
            return;
        }
        lock (clientsLock) clients.Add(conn);
        Enqueue(id, 0, null);
        Debug.Log("[LAN] client " + id + " connected from " + conn.Remote);

        try
        {
            while (running && conn.IsOpen)
            {
                byte[] payload;
                int opcode;
                if (!ReadWebSocketFrame(stream, out opcode, out payload)) break;
                if (opcode == 8) break;
                if (opcode == 9)
                {
                    conn.SendPong(payload);
                    continue;
                }
                if (opcode != 1) continue;
                Enqueue(id, 2, Encoding.UTF8.GetString(payload));
            }
        }
        catch (Exception e)
        {
            Debug.Log("[LAN] client " + id + " read ended: " + e.Message);
        }
        finally
        {
            lock (clientsLock) clients.Remove(conn);
            conn.Close();
            Enqueue(id, 1, null);
            Debug.Log("[LAN] client " + id + " disconnected");
        }
    }

    private static bool ReadExact(NetworkStream stream, byte[] buffer, int offset, int count)
    {
        int remaining = count;
        while (remaining > 0)
        {
            int r = stream.Read(buffer, offset, remaining);
            if (r <= 0) return false;
            offset += r;
            remaining -= r;
        }
        return true;
    }

    private static bool ReadWebSocketFrame(NetworkStream stream, out int opcode, out byte[] payload)
    {
        opcode = 0;
        payload = null;
        byte[] head = new byte[2];
        if (!ReadExact(stream, head, 0, 2)) return false;
        opcode = head[0] & 0x0F;
        bool masked = (head[1] & 0x80) != 0;
        long length = head[1] & 0x7F;
        if (length == 126)
        {
            byte[] ext = new byte[2];
            if (!ReadExact(stream, ext, 0, 2)) return false;
            length = ((long)ext[0] << 8) | ext[1];
        }
        else if (length == 127)
        {
            byte[] ext = new byte[8];
            if (!ReadExact(stream, ext, 0, 8)) return false;
            length = 0;
            for (int i = 0; i < 8; i++) length = (length << 8) | ext[i];
        }
        if (length < 0 || length > 4 * 1024 * 1024) return false;
        byte[] mask = null;
        if (masked)
        {
            mask = new byte[4];
            if (!ReadExact(stream, mask, 0, 4)) return false;
        }
        payload = new byte[(int)length];
        if (length > 0 && !ReadExact(stream, payload, 0, (int)length)) return false;
        if (masked)
        {
            for (int i = 0; i < payload.Length; i++) payload[i] = (byte)(payload[i] ^ mask[i % 4]);
        }
        return true;
    }

    private class ClientConnection
    {
        private readonly TcpClient tcp;
        private readonly NetworkStream stream;
        private readonly object sendLock = new object();
        private volatile bool open = true;
        public readonly string Remote;
        public readonly int Id;

        public bool IsOpen => open;

        public ClientConnection(TcpClient tcp, NetworkStream stream, int id)
        {
            this.tcp = tcp;
            this.stream = stream;
            Id = id;
            try
            {
                Remote = tcp.Client.RemoteEndPoint != null ? tcp.Client.RemoteEndPoint.ToString() : "?";
            }
            catch
            {
                Remote = "?";
            }
        }

        public bool SendText(string text)
        {
            return SendFrame(0x1, Encoding.UTF8.GetBytes(text ?? string.Empty));
        }

        public bool SendPong(byte[] payload)
        {
            return SendFrame(0xA, payload ?? new byte[0]);
        }

        private bool SendFrame(int opcode, byte[] payload)
        {
            if (!open) return false;
            lock (sendLock)
            {
                if (!open) return false;
                try
                {
                    WriteFrame(opcode, payload);
                    return true;
                }
                catch
                {
                    open = false;
                    try { tcp.Close(); } catch { }
                    return false;
                }
            }
        }

        private void WriteFrame(int opcode, byte[] payload)
        {
            int len = payload.Length;
            byte[] header;
            if (len < 126)
            {
                header = new byte[2];
                header[0] = (byte)(0x80 | opcode);
                header[1] = (byte)len;
            }
            else if (len <= 65535)
            {
                header = new byte[4];
                header[0] = (byte)(0x80 | opcode);
                header[1] = 126;
                header[2] = (byte)((len >> 8) & 0xFF);
                header[3] = (byte)(len & 0xFF);
            }
            else
            {
                header = new byte[10];
                header[0] = (byte)(0x80 | opcode);
                header[1] = 127;
                long l = len;
                for (int i = 0; i < 8; i++) header[2 + i] = (byte)((l >> (8 * (7 - i))) & 0xFF);
            }
            stream.Write(header, 0, header.Length);
            if (len > 0) stream.Write(payload, 0, len);
            stream.Flush();
        }

        public void Close()
        {
            open = false;
            try { stream.Close(); } catch { }
            try { tcp.Close(); } catch { }
        }
    }
}
#endif
