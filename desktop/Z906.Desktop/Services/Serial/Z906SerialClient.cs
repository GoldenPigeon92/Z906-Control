using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.Ports;
using System.Threading;
using Z906.Shared.Models;

namespace Z906.Desktop.Services.Serial;

public sealed class Z906SerialClient : IDisposable
{
    private readonly object _lock = new();
    private SerialPort? _ser;

    public string Device { get; }
    public double Timeout { get; }

    public Z906SerialClient(string device, double timeout = Z906Protocol.DefaultTimeout)
    {
        Device = device;
        Timeout = timeout;
    }

    public void Open()
    {
        lock (_lock)
        {
            if (_ser is { IsOpen: true })
                return;

            _ser ??= new SerialPort(Device, Z906Protocol.BaudRate, Parity.Odd, 8, StopBits.One)
            {
                ReadTimeout = (int)Math.Round(Timeout * 1000),
                WriteTimeout = (int)Math.Round(Timeout * 1000),
            };
            _ser.Open();
        }
    }

    public void Close()
    {
        lock (_lock)
        {
            if (_ser is not null)
            {
                if (_ser.IsOpen)
                    _ser.Close();
                _ser.Dispose();
                _ser = null;
            }
        }
    }

    private SerialPort EnsureOpen()
    {
        if (_ser is null || !_ser.IsOpen)
            Open();
        return _ser!;
    }

    private void Drain()
    {
        var ser = EnsureOpen();
        int previous = ser.ReadTimeout;
        ser.ReadTimeout = 10;
        try
        {
            var buffer = new byte[64];
            while (true)
            {
                int read;
                try
                {
                    read = ser.Read(buffer, 0, buffer.Length);
                }
                catch (TimeoutException)
                {
                    break;
                }

                if (read == 0)
                    break;
            }
        }
        finally
        {
            ser.ReadTimeout = previous;
        }
    }

    private byte[] ReadExact(int count)
    {
        var ser = EnsureOpen();
        var buffer = new List<byte>(count);
        var chunk = new byte[Math.Max(count, 64)];
        long deadline = Environment.TickCount64 + (long)((Timeout + 0.5) * 1000);

        while (buffer.Count < count)
        {
            if (Environment.TickCount64 > deadline)
                throw new Z906Exception($"serial read timeout after {buffer.Count}/{count} bytes");

            int read;
            try
            {
                read = ser.Read(chunk, 0, count - buffer.Count);
            }
            catch (TimeoutException)
            {
                continue;
            }

            for (int i = 0; i < read; i++)
                buffer.Add(chunk[i]);
        }

        return buffer.ToArray();
    }

    private byte[] FetchStatusFrame()
    {
        var ser = EnsureOpen();
        Drain();
        ser.Write(new[] { Z906Protocol.GetStatus }, 0, 1);

        var header = ReadExact(Z906Protocol.StatusHeaderLen);
        if (header[Z906Protocol.StatusStx] != Z906Protocol.ExpStx)
            throw new Z906StatusFrameException($"bad STX 0x{header[Z906Protocol.StatusStx]:02X}");
        if (header[Z906Protocol.StatusModel] != Z906Protocol.ExpModelStatus)
            throw new Z906StatusFrameException($"bad model 0x{header[Z906Protocol.StatusModel]:02X}");

        int payloadLen = header[Z906Protocol.StatusLength];
        int totalLen = payloadLen + 4;
        if (totalLen > Z906Protocol.StatusFrameMaxLen)
            throw new Z906StatusFrameException(
                $"payload length {payloadLen} exceeds cap {Z906Protocol.StatusFrameMaxLen - 4}");

        var rest = ReadExact(payloadLen + 1);
        var frame = new byte[header.Length + rest.Length];
        Buffer.BlockCopy(header, 0, frame, 0, header.Length);
        Buffer.BlockCopy(rest, 0, frame, header.Length, rest.Length);
        return frame;
    }

    public Z906Status FetchStatus()
    {
        lock (_lock)
        {
            var frame = FetchStatusFrame();
            byte expected = Z906Protocol.Lrc(frame);
            if (frame[^1] != expected)
                throw new Z906StatusFrameException($"bad LRC 0x{frame[^1]:02X} (want 0x{expected:02X})");
            return Z906Protocol.ParseStatus(frame);
        }
    }

    public byte SendCommand(byte command)
    {
        lock (_lock)
        {
            var ser = EnsureOpen();
            Drain();
            ser.Write(new[] { command }, 0, 1);
            return ReadExact(1)[0];
        }
    }

    public void SetLevel(int offset, int value)
    {
        if (offset < Z906Protocol.StatusMainLevel || offset > Z906Protocol.StatusSubLevel)
            throw new Z906Exception($"offset 0x{offset:02X} is not a writable level");

        value = Math.Clamp(value, 0, Z906Protocol.MaxVolume);
        lock (_lock)
        {
            var ser = EnsureOpen();
            var frame = FetchStatusFrame();
            if (offset >= frame.Length - 1)
                throw new Z906StatusFrameException($"offset 0x{offset:02X} outside frame (len {frame.Length})");

            frame[offset] = (byte)value;
            frame[^1] = Z906Protocol.Lrc(frame);
            ser.Write(frame, 0, frame.Length);
            ReadExact(Z906Protocol.AckFrameLen);
        }
    }

    public void PowerOn(byte effect = Z906Protocol.SelectEffectNo)
    {
        lock (_lock)
        {
            var ser = EnsureOpen();
            Drain();
            ser.Write(
                new[]
                {
                    Z906Protocol.PwmOn,
                    Z906Protocol.PwmOn,
                    effect,
                    Z906Protocol.MuteOff,
                    Z906Protocol.MuteOn,
                    (byte)0x30,
                    Z906Protocol.MuteOff,
                },
                0,
                7);
            Thread.Sleep(250);
            Drain();
        }
    }

    public void PowerOff()
    {
        lock (_lock)
        {
            SendCommand(Z906Protocol.PwmOff);
            Thread.Sleep(300);
        }
    }

    public void SaveSettings()
    {
        lock (_lock)
        {
            var ser = EnsureOpen();
            Drain();
            ser.Write(new[] { Z906Protocol.EepromSave }, 0, 1);
            Thread.Sleep(100);
            Drain();
        }
    }

    public int MainTemp()
    {
        lock (_lock)
        {
            var ser = EnsureOpen();
            Drain();
            ser.Write(new[] { Z906Protocol.GetTemp }, 0, 1);
            var frame = ReadExact(Z906Protocol.TempFrameLen);
            if (frame[0] != Z906Protocol.GetTemp)
                throw new Z906StatusFrameException($"temp frame missing echo: 0x{frame[0]:02X}");
            if (frame[1] != Z906Protocol.ExpStx || frame[2] != Z906Protocol.ExpModelTemp)
                throw new Z906StatusFrameException(
                    $"temp frame bad header 0x{frame[1]:02X} 0x{frame[2]:02X}");
            return frame[7];
        }
    }

    public void Dispose() => Close();
}
