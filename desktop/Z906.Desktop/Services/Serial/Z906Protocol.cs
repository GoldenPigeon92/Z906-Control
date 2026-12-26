using System;
using System.Collections.Generic;
using System.Linq;
using Z906.Shared.Models;

namespace Z906.Desktop.Services.Serial;

public class Z906Exception : Exception
{
    public Z906Exception(string message) : base(message) { }
}

public sealed class Z906StatusFrameException : Z906Exception
{
    public Z906StatusFrameException(string message) : base(message) { }
}

public static class Z906Protocol
{
    public const int BaudRate = 57600;
    public const double DefaultTimeout = 1.0;
    public const int MaxVolume = 43;

    public const int StatusHeaderLen = 3;
    public const int StatusFrameMaxLen = 0x20;
    public const int AckFrameLen = 0x05;
    public const int TempFrameLen = 0x0A;

    public const byte SelectInput1 = 0x02;
    public const byte SelectInput2 = 0x05;
    public const byte SelectInput3 = 0x03;
    public const byte SelectInput4 = 0x04;
    public const byte SelectInput5 = 0x06;
    public const byte SelectInputAux = 0x07;

    public const byte LevelMainUp = 0x08;
    public const byte LevelMainDown = 0x09;
    public const byte LevelSubUp = 0x0A;
    public const byte LevelSubDown = 0x0B;
    public const byte LevelCenterUp = 0x0C;
    public const byte LevelCenterDown = 0x0D;
    public const byte LevelRearUp = 0x0E;
    public const byte LevelRearDown = 0x0F;

    public const byte PwmOff = 0x10;
    public const byte PwmOn = 0x11;

    public const byte SelectEffect3D = 0x14;
    public const byte SelectEffect41 = 0x15;
    public const byte SelectEffect21 = 0x16;
    public const byte SelectEffectNo = 0x35;

    public const byte EepromSave = 0x36;
    public const byte MuteOn = 0x38;
    public const byte MuteOff = 0x39;

    public const byte GetTemp = 0x25;
    public const byte GetStatus = 0x34;

    public const int StatusStx = 0x00;
    public const int StatusModel = 0x01;
    public const int StatusLength = 0x02;
    public const int StatusMainLevel = 0x03;
    public const int StatusRearLevel = 0x04;
    public const int StatusCenterLevel = 0x05;
    public const int StatusSubLevel = 0x06;
    public const int StatusCurrentInput = 0x07;
    public const int StatusMuteFlag = 0x08;
    public const int StatusFxInput4 = 0x09;
    public const int StatusFxInput5 = 0x0A;
    public const int StatusFxInput2 = 0x0B;
    public const int StatusFxInputAux = 0x0C;
    public const int StatusFxInput1 = 0x0D;
    public const int StatusFxInput3 = 0x0E;
    public const int StatusSpdifStatus = 0x0F;
    public const int StatusStandby = 0x14;
    public const int StatusAutoStandby = 0x16;

    public const byte ExpStx = 0xAA;
    public const byte ExpModelStatus = 0x0A;
    public const byte ExpModelTemp = 0x0C;

    public const int Effect3D = 0x00;
    public const int Effect21 = 0x01;
    public const int Effect41 = 0x02;
    public const int EffectNo = 0x03;

    public const int FallbackMain = 25;

    public static readonly Dictionary<int, string> InputNames = new()
    {
        [1] = "trs-5.1",
        [2] = "rca-2.0",
        [3] = "optical-1",
        [4] = "optical-2",
        [5] = "coaxial",
        [6] = "aux",
    };

    public static readonly Dictionary<string, int> InputAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["1"] = 1, ["trs"] = 1, ["trs-5.1"] = 1,
        ["2"] = 2, ["rca"] = 2, ["rca-2.0"] = 2,
        ["3"] = 3, ["optical-1"] = 3, ["opt1"] = 3,
        ["4"] = 4, ["optical-2"] = 4, ["opt2"] = 4,
        ["5"] = 5, ["coaxial"] = 5, ["coax"] = 5,
        ["6"] = 6, ["aux"] = 6, ["trs-2.0"] = 6,
    };

    public static readonly Dictionary<int, byte> InputCommands = new()
    {
        [1] = SelectInput1,
        [2] = SelectInput2,
        [3] = SelectInput3,
        [4] = SelectInput4,
        [5] = SelectInput5,
        [6] = SelectInputAux,
    };

    public static readonly Dictionary<int, string> EffectNames = new()
    {
        [Effect3D] = "3d",
        [Effect21] = "2.1",
        [Effect41] = "4.1",
        [EffectNo] = "none",
    };

    public static readonly Dictionary<string, int> EffectAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["3d"] = Effect3D,
        ["2.1"] = Effect21,
        ["4.1"] = Effect41,
        ["none"] = EffectNo,
        ["off"] = EffectNo,
        ["no"] = EffectNo,
    };

    public static readonly Dictionary<int, byte> EffectCommands = new()
    {
        [Effect3D] = SelectEffect3D,
        [Effect21] = SelectEffect21,
        [Effect41] = SelectEffect41,
        [EffectNo] = SelectEffectNo,
    };

    public static readonly Dictionary<int, string> EffectKeyByInput = new()
    {
        [1] = "input_1",
        [2] = "input_2",
        [3] = "input_3",
        [4] = "input_4",
        [5] = "input_5",
        [6] = "aux",
    };

    public static readonly Dictionary<string, (int Offset, byte Up, byte Down)> Channels =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["main"] = (StatusMainLevel, LevelMainUp, LevelMainDown),
            ["rear"] = (StatusRearLevel, LevelRearUp, LevelRearDown),
            ["center"] = (StatusCenterLevel, LevelCenterUp, LevelCenterDown),
            ["sub"] = (StatusSubLevel, LevelSubUp, LevelSubDown),
        };

    public static byte Lrc(byte[] frame)
    {
        int checksum = 0;
        for (int i = 1; i < frame.Length - 1; i++)
            checksum = (checksum - frame[i]) & 0xFF;
        return (byte)checksum;
    }

    public static string FormatHex(byte[] data) => string.Join(" ", data.Select(b => b.ToString("X2")));

    public static string ParseInput(string value)
    {
        var key = (value ?? "").Trim();
        if (InputAliases.TryGetValue(key, out var number))
            return InputNames[number];
        throw new Z906Exception($"unknown input '{value}'");
    }

    public static int ParseEffect(string value)
    {
        var key = (value ?? "").Trim();
        if (EffectAliases.TryGetValue(key, out var effect))
            return effect;
        throw new Z906Exception($"unknown effect '{value}'");
    }

    public static string ParseChannel(string value)
    {
        var key = (value ?? "").Trim();
        if (Channels.ContainsKey(key))
            return key.ToLowerInvariant();
        throw new Z906Exception($"unknown channel '{value}'");
    }

    public static string EffectName(int effectId) =>
        EffectNames.TryGetValue(effectId, out var name) ? name : "none";

    public static Z906Status ParseStatus(byte[] frame)
    {
        if (frame.Length < StatusAutoStandby + 2)
            throw new Z906StatusFrameException($"status frame too short ({frame.Length} bytes)");
        if (frame[StatusStx] != ExpStx)
            throw new Z906StatusFrameException($"bad STX 0x{frame[StatusStx]:02X}");
        if (frame[StatusModel] != ExpModelStatus)
            throw new Z906StatusFrameException($"bad model 0x{frame[StatusModel]:02X}");

        int input = frame[StatusCurrentInput] + 1;
        return new Z906Status
        {
            MainLevel = frame[StatusMainLevel],
            RearLevel = frame[StatusRearLevel],
            CenterLevel = frame[StatusCenterLevel],
            SubLevel = frame[StatusSubLevel],
            CurrentInput = input,
            CurrentInputName = InputNames.TryGetValue(input, out var inputName) ? inputName : "unknown",
            Mute = frame[StatusMuteFlag] != 0,
            Effects = new Dictionary<string, string>
            {
                ["input_1"] = EffectName(frame[StatusFxInput1]),
                ["input_2"] = EffectName(frame[StatusFxInput2]),
                ["input_3"] = EffectName(frame[StatusFxInput3]),
                ["input_4"] = EffectName(frame[StatusFxInput4]),
                ["input_5"] = EffectName(frame[StatusFxInput5]),
                ["aux"] = EffectName(frame[StatusFxInputAux]),
            },
            SignalStatus = frame[StatusSpdifStatus],
            Standby = frame[StatusStandby] != 0,
            AutoStandby = frame[StatusAutoStandby] == 0,
            RawFrame = FormatHex(frame),
        };
    }
}
