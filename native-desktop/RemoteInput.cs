using System.Buffers.Binary;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Alvis.Native;

[Flags]
internal enum RemoteRights:byte { Mouse=1, Keyboard=2, Audio=4, Clipboard=8, Drag=16 }

// Commands are accepted only in an approved account session. No system-wide
// input hooks: the viewer sends events from its focused image alone.
internal sealed class RemoteInput(RemoteRights rights,Action<int,int,int,int> emit)
{
    readonly HashSet<byte> heldKeys=[];
    readonly HashSet<byte> heldButtons=[];
    internal void Release()
    {
        foreach(var key in heldKeys)emit(10,key,0,0);
        foreach(var button in heldButtons)emit(button+1,0,0,0);
        heldKeys.Clear();
        heldButtons.Clear();
    }

    internal static Point Position(Rectangle bounds,ushort x,ushort y)=>new(
        bounds.Left+(int)Math.Round(x*(bounds.Width-1)/65535d),
        bounds.Top+(int)Math.Round(y*(bounds.Height-1)/65535d));

    internal void Accept(ReadOnlySpan<byte> packet,Rectangle bounds)
    {
        if(packet.Length==0)return;
        byte op=packet[0];
        if(op==0){Release();return;}
        if(op is 9 or 10 && packet.Length==2 && rights.HasFlag(RemoteRights.Keyboard))
        {
            byte key=packet[1];
            if(key is <8 or >=255)return;
            if(op==9)heldKeys.Add(key);
            else if(!heldKeys.Remove(key))return;
            emit(op,key,0,0);
            return;
        }
        if(!rights.HasFlag(RemoteRights.Mouse) || op is <1 or >8 ||
            packet.Length!=(op==8?7:5) || bounds.Width<=0 || bounds.Height<=0)return;
        var point=Position(bounds,BinaryPrimitives.ReadUInt16LittleEndian(packet[1..]),BinaryPrimitives.ReadUInt16LittleEndian(packet[3..]));
        if(op is 2 or 4 or 6)heldButtons.Add(op);
        if(op is 3 or 5 or 7 && !heldButtons.Remove((byte)(op-1)))return;
        emit(1,point.X,point.Y,0);
        if(op!=1)emit(op,0,0,op==8?Math.Clamp((int)BinaryPrimitives.ReadInt16LittleEndian(packet[5..]),-1200,1200):0);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MouseInput{public int X,Y,Data;public uint Flags,Time;public UIntPtr Extra;}
    [StructLayout(LayoutKind.Sequential)]
    struct KeyInput{public ushort Key,Scan;public uint Flags,Time;public UIntPtr Extra;}
    [StructLayout(LayoutKind.Explicit)]
    struct Payload{[FieldOffset(0)]public MouseInput Mouse;[FieldOffset(0)]public KeyInput Key;}
    [StructLayout(LayoutKind.Sequential)]
    struct Input{public uint Type;public Payload Data;}
    [DllImport("user32.dll")]static extern uint SendInput(uint count,ref Input input,int size);
    [DllImport("user32.dll")]static extern bool SetCursorPos(int x,int y);

    // Any character, whatever the keyboard layout.
    // A mouse event that moves nothing. Windows only lets a program change the window in front if the last input was its own.
    internal static void Touch(){var input=new Input();SendInput(1,ref input,Marshal.SizeOf<Input>());}
    internal static void Letter(char letter)
    {
        foreach(uint up in new[]{0u,2u})
        {
            Input input=new(){Type=1};
            input.Data.Key=new KeyInput{Scan=letter,Flags=4|up};
            SendInput(1,ref input,Marshal.SizeOf<Input>());
        }
    }

    internal static void Windows(int op,int x,int y,int delta)
    {
        if(op==1){SetCursorPos(x,y);return;}
        Input input=new();
        if(op is 9 or 10)
        {
            input.Type=1;
            bool extended=x is >=0x21 and <=0x28 or 0x2D or 0x2E or 0x5B or 0x5C or 0x6F or 0xA3 or 0xA5;
            input.Data.Key=new KeyInput{Key=(ushort)x,Flags=(extended?1u:0u)|(op==10?2u:0u)};
        }
        else input.Data.Mouse=new MouseInput{Data=delta,Flags=op switch{2=>2u,3=>4u,4=>8u,5=>16u,6=>32u,7=>64u,8=>0x800u,_=>0u}};
        SendInput(1,ref input,Marshal.SizeOf<Input>());
    }
}
