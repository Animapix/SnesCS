// SPDX-License-Identifier: MPL-2.0
using System.Buffers.Binary;
using System.Text;

// ARAM image loaded at $0200. SPC700 driver, DSP directory at $0300, data at $0700.
static class AudioCompiler
{
    // The echo buffer ends below the IPL window at $FFC0. Its start is page-aligned and its length
    // a multiple of 2 KB, so up to 192 bytes stay unused before $FFC0.
    public static int EchoStart(int steps) => steps == 0 ? 0xffc0 : (0xffc0 - 2048 * steps) & 0xff00;

    public static byte[] Build(string project, string sdk, IReadOnlyList<string> files, bool groupMixer, bool switchable, HashSet<int> samplesInBank, int echoSteps, out string budget)
    {
        int top = EchoStart(echoSteps);
        byte[] image=new byte[0x500];
        string source = ProjectFiles.CustomAudioDriver(project) ?? Path.Combine(sdk, "Native", switchable ? (groupMixer ? "driver-banks-mixer.spc" : "driver-banks.spc") : groupMixer ? "driver-mixer.spc" : "driver.spc");
        byte[] driver=Asar.Assembler(sdk,source);
        if(driver.Length == 0 || (!groupMixer && !switchable && driver.Length > 256)) throw new InvalidDataException($"{source}: the driver must fit in $0200-$02FF.");
        if (groupMixer || switchable) Array.Resize(ref image, Math.Max(image.Length, driver.Length));
        driver.CopyTo(image,0);
        using var output=new MemoryStream();
        output.Write(image);
        if(files.Count>255) throw new InvalidDataException("255 WAV samples at most.");
        // Looped synthetic instrument, index 0. One cycle of 16 samples.
        Append(0,[0xb3,0x23,0x56,0x76,0x53,0xfe,0xba,0x9a,0xbd]);
        if (switchable)
        {
            // Unloaded instrument IDs point to a silent END block, never stale BRR data.
            int silent = (int)output.Length + 0x200;
            output.Write(new byte[] { 1,0,0,0,0,0,0,0,0 });
            for (int id = 1; id <= 255; id++)
            {
                output.Position = 0x100 + 4 * id;
                for (int ptr = 0; ptr < 2; ptr++) { output.WriteByte((byte)silent); output.WriteByte((byte)(silent >> 8)); }
            }
            output.Position = output.Length;
        }
        for(int i=0;i<files.Count;i++)
            if (samplesInBank == null || samplesInBank.Contains(i+1))
            try { var sample=Encoder(files[i]); Append(i+1,sample.Data,sample.LoopOffset); }
            catch(Exception e) { throw new InvalidDataException($"{files[i]}: {e.Message}",e); }
        // Count allocated regions, including padding in the driver's first page.
        int driverRegion = image.Length - 1024;
        int samples = checked((int)output.Length - image.Length);
        int free = top - (0x0200 + (int)output.Length);
        string echo = echoSteps == 0 ? "SDK echo buffer 0" : $"SDK echo buffer {2048 * echoSteps} for {16 * echoSteps} ms, alignment {0xffc0 - top - 2048 * echoSteps}";
        budget = $"Audio RAM: {65536 - free}/65536 bytes allocated, {free} free " +
            $"(driver region {driverRegion}, DSP directory 1024, BRR {samples}, " +
            $"{echo}, low memory and IPL window 576).";
        return output.ToArray();
        void Append(int index,byte[] brr,int loopOffset=0)
        {
            int addr=checked((int)output.Length+0x200);
            if(addr+brr.Length>top) throw new InvalidDataException($"Audio RAM: {brr.Length} BRR bytes required, {top-addr} available (over by {addr+brr.Length-top} bytes)." +
                (echoSteps == 0 ? "" : $" The {16 * echoSteps} ms echo reserves {0xffc0 - top} bytes: shorten it in Audio.EnableEcho or remove samples."));
            output.Position=0x100+4*index;
            output.WriteByte((byte)addr);output.WriteByte((byte)(addr>>8));
            int loopAddress=addr+loopOffset;
            output.WriteByte((byte)loopAddress);output.WriteByte((byte)(loopAddress>>8));
            output.Position=output.Length;output.Write(brr);
        }
    }
    // A windowed sinc interpolates the PCM and filters frequencies above the output Nyquist limit.
    static byte[] ResampleTo32000(byte[] pcm, int sourceRate)
    {
        const int outputRate = 32000, radius = 24;
        int sourceCount = pcm.Length / 2;
        long outputCount = Math.Max(1L, ((long)sourceCount * outputRate + sourceRate / 2) / sourceRate);
        if ((outputCount + 15) / 16 * 9 > 0x10000)
            throw new InvalidDataException("Sample too large for the audio RAM.");

        var result = new byte[2 * (int)outputCount];
        double cutoff = Math.Min(1.0, (double)outputRate / sourceRate);
        for (int i = 0; i < outputCount; i++)
        {
            double position = (long)i * sourceRate / (double)outputRate;
            int center = (int)position;
            double sum = 0, weightSum = 0;
            int first = Math.Max(0, center - radius + 1);
            int last = Math.Min(sourceCount - 1, center + radius);
            for (int j = first; j <= last; j++)
            {
                double offset = position - j;
                double x = Math.PI * cutoff * offset;
                double sinc = x == 0 ? 1 : Math.Sin(x) / x;
                double window = 0.5 * (1 + Math.Cos(Math.PI * offset / radius));
                double weight = sinc * window;
                sum += BinaryPrimitives.ReadInt16LittleEndian(pcm.AsSpan(2 * j)) * weight;
                weightSum += weight;
            }
            short sample = (short)Math.Clamp(Math.Round(sum / weightSum), short.MinValue, short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(result.AsSpan(2 * i), sample);
        }
        return result;
    }

    static (byte[] Data,int LoopOffset) Encoder(string path)
    {
        using var r=new BinaryReader(File.OpenRead(path));
        string Tag()=>Encoding.ASCII.GetString(r.ReadBytes(4));
        if(Tag()!="RIFF") throw new InvalidDataException("Expected a RIFF header.");
        r.ReadUInt32();
        if(Tag()!="WAVE") throw new InvalidDataException("Expected the WAV format.");
        int rate = 0;
        bool valid=false;
        byte[] data=[];
        long loopStart=-1, loopEnd=0;
        while(r.BaseStream.Position+8<=r.BaseStream.Length)
        {
            string tag=Tag(); int len=r.ReadInt32();
            if(len<0 || len>r.BaseStream.Length-r.BaseStream.Position) throw new InvalidDataException("Truncated WAV chunk.");
            long next=r.BaseStream.Position+len+(len&1);
            if(tag=="fmt " && len>=16)
            {
                int format=r.ReadUInt16(),channels=r.ReadUInt16();
                rate=r.ReadInt32();
                r.ReadInt32();r.ReadUInt16();int bits=r.ReadUInt16();
                valid=format==1 && channels==1 && (rate is 22050 or 32000 or 44100) && bits==16;
            }
            if(tag=="data") data=r.ReadBytes(len);
            if(tag=="smpl" && len>=36)
            {
                r.BaseStream.Position+=28;
                uint loops=r.ReadUInt32();
                if(loops!=0)
                {
                    if(loops!=1 || len<60) throw new InvalidDataException("Only one continuous WAV loop is supported.");
                    r.BaseStream.Position+=8;
                    if(r.ReadUInt32()!=0) throw new InvalidDataException("The WAV loop must play forward.");
                    loopStart=r.ReadUInt32();
                    loopEnd=(long)r.ReadUInt32()+1;
                    if(r.ReadUInt32()!=0 || r.ReadUInt32()!=0) throw new InvalidDataException("The WAV loop must be whole and infinite.");
                }
            }
            r.BaseStream.Position=next;
        }
        if(!valid || data.Length<2 || data.Length%2!=0) throw new InvalidDataException("Export as 16-bit mono PCM at 22,050, 32,000 or 44,100 Hz.");
        if (loopStart >= 0 && (loopStart >= loopEnd || loopEnd > data.Length / 2))
            throw new InvalidDataException($"WAV loop [{loopStart}, {loopEnd - 1}] (inclusive) is outside the valid ordered range 0..{data.Length / 2 - 1} at {rate} Hz.");
        if (rate != 32000) data = ResampleTo32000(data, rate);
        int end=data.Length, loopOffset=0;
        if(loopStart>=0)
        {
            long first=(loopStart*32000+8L*rate)/(16L*rate);
            long last=Math.Min((loopEnd*32000+8L*rate)/(16L*rate),data.Length/32);
            if (first >= last)
            {
                double convertedLength = (loopEnd - loopStart) * 32000.0 / rate;
                throw new InvalidDataException(FormattableString.Invariant(
                    $"WAV loop [{loopStart}, {loopEnd - 1}] (inclusive) at {rate} Hz: {convertedLength:0.##} samples at 32000 Hz before BRR alignment; no complete loop block remains. Adjust the loop markers to span at least one 16-sample BRR block."));
            }
            loopOffset=checked((int)first*9);
            end=checked((int)last*32);
        }
        var blocks=new List<byte>();
        for(int p=0;p<end;p+=32)
        {
            int[] samples=new int[16];
            for(int i=0;i<16 && p+2*i<data.Length;i++) samples[i]=BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(p+2*i));
            int range=0;
            while(range<12 && samples.Any(s=>s<(-8<<range) || s>(7<<range))) range++;
            blocks.Add((byte)((range<<4)|(p+32>=end?(loopStart>=0?3:1):0)));
            for(int i=0;i<16;i+=2)
            {
                int Nibble(int sample)=>Math.Clamp((int)Math.Round((double)sample/(1<<range)),-8,7)&15;
                blocks.Add((byte)((Nibble(samples[i])<<4)|Nibble(samples[i+1])));
            }
        }
        return (blocks.ToArray(),loopOffset);
    }
}
