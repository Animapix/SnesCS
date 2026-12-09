// SPDX-License-Identifier: MPL-2.0
using System.Buffers.Binary;

// SMF 0/1 sequence: seven music voices and one voice left for sound effects.
// Absolute timestamps in frames. The conversion takes tempo changes into account.
static class Midi
{
    record Event(long Tick,int Order,int Status,int A,int B);
    public static byte[] Convertir(byte[] data,bool pal, (int Sample,int Root)[] bank=null, int musicVoices=7, string path="MIDI")
    {
        int p=0,order=0;
        int U16(){int v=BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(p));p+=2;return v;}
        int U32(){int v=BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(p));p+=4;return v;}
        void Tag(string name)
        {
            if(!data.AsSpan(p).StartsWith(System.Text.Encoding.ASCII.GetBytes(name))) throw new InvalidDataException($"Expected a {name} chunk.");
            p+=4;
        }
        int Variable(int end)
        {
            int v=0;
            for(int i=0;i<4 && p<end;i++)
            {
                int b=data[p++];v=(v<<7)|(b&127);
                if(b<128) return v;
            }
            throw new InvalidDataException("Invalid MIDI duration.");
        }
        Tag("MThd");
        if(U32()!=6) throw new InvalidDataException("Invalid MIDI header.");
        int format=U16(),tracks=U16(),division=U16();
        if(format>1 || tracks==0 || division is 0 or >=32768) throw new InvalidDataException("Export a type 0 or 1 MIDI file in ticks per quarter note.");
        List<Event> events=[];
        long endTick=0;
        for(int track=0;track<tracks;track++)
        {
            Tag("MTrk");int length=U32(),end=checked(p+length);
            if(length<0 || end>data.Length) throw new InvalidDataException("Truncated MIDI track.");
            long tick=0;int running=0;
            while(p<end)
            {
                tick+=Variable(end);
                int status=data[p];
                if(status>=128){p++;running=status<240?status:0;}else status=running;
                if(status==0xff)
                {
                    int meta=data[p++],count=Variable(end);
                    if(count>end-p) throw new InvalidDataException("Truncated MIDI event.");
                    if(meta==0x51)
                    {
                        if(count!=3) throw new InvalidDataException("Invalid MIDI tempo.");
                        int tempo=(data[p]<<16)|(data[p+1]<<8)|data[p+2];
                        if(tempo==0) throw new InvalidDataException("Zero tempo.");
                        events.Add(new(tick,order++,0xff,tempo,0));
                    }
                    p+=count; continue;
                }
                int high=status>>4;
                if(high is not (8 or 9 or 12)) throw new InvalidDataException($"MIDI event ${status:X2} is not supported. Export notes and tempo only.");
                int note=data[p++];int velocity=high==12?0:data[p++];
                if(p>end || note>127 || velocity>127) throw new InvalidDataException("Invalid MIDI note.");
                if(high==12 && note!=0) throw new InvalidDataException("Use MIDI program 0 or remove the instrument change.");
                if(high!=12) events.Add(new(tick,order++,status,note,velocity));
            }
            endTick=Math.Max(endTick,tick);
        }
        events.Add(new(endTick,order++,0xfe,0,0));
        long last=0;decimal micros=0;int tempoNow=500000;
        var active=new Dictionary<(int Channel,int Note),int>();
        using var buffer=new MemoryStream();using var writer=new BinaryWriter(buffer);
        foreach(var e in events.OrderBy(e=>e.Tick).ThenBy(e=>e.Order))
        {
            micros+=(decimal)(e.Tick-last)*tempoNow/division;last=e.Tick;
            int frame=checked((int)decimal.Round(micros*(pal?50:60)/1000000,0,MidpointRounding.AwayFromZero));
            if(e.Status==0xff){tempoNow=e.A;continue;}
            if(e.Status==0xfe)
            {
                if(active.Count>0) throw new InvalidDataException("End all notes before the end of the MIDI file.");
                Write(frame,255,0,0);break;
            }
            var key=(e.Status&15,e.A);
            if(e.Status>>4==9 && e.B!=0)
            {
                if(active.ContainsKey(key)) throw new InvalidDataException("Two identical notes overlap on the same channel.");
                int voice=0;while(active.ContainsValue(voice)) voice++;
                if(voice>=musicVoices) throw new InvalidDataException($"{path}: MIDI requires more than {musicVoices} simultaneous notes at frame {frame} ({8-musicVoices} sound effect voices reserved).");
                int channel=e.Status&15;
                if(bank!=null && channel>=bank.Length) throw new InvalidDataException($"MIDI channel {channel+1} is missing from the bank.");
                var (sample,root)=bank==null ? (0,69) : bank[channel];
                double basePitch=sample==0 ? 440*4096.0/2000 : 4096;
                int pitch=(int)Math.Round(basePitch*Math.Pow(2,(e.A-root)/12.0));
                if(pitch>16383) throw new InvalidDataException($"Note {e.A} is too high for this instrument.");
                active[key]=voice;Write(frame,voice,pitch,e.B,sample);
            }
            else if(active.Remove(key,out int voice)) Write(frame,128+voice,0,0);
        }
        return buffer.ToArray();
        void Write(int frame,int cmd,int pitch,int volume,int sample=0)
        {
            writer.Write(frame);writer.Write((byte)cmd);writer.Write((ushort)pitch);writer.Write((byte)volume);writer.Write((byte)sample);
        }
    }
}
