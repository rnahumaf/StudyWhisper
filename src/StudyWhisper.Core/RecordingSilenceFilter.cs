namespace StudyWhisper.Core;

// Sample offsets are relative to the original window, before removing silence.
internal readonly record struct RecordingRange(int Start,int End)
{
    public int Length=>End-Start;
    public static byte[] Encode(ReadOnlySpan<short> pcm,RecordingRange[] ranges)
    {
        if(ranges.Length==1)return Wav.Encode(pcm.Slice(ranges[0].Start,ranges[0].Length));
        var compact=new short[ranges.Sum(r=>r.Length)];
        try
        {
            var at=0;
            foreach(var range in ranges)
            {
                pcm.Slice(range.Start,range.Length).CopyTo(compact.AsSpan(at));
                at+=range.Length;
            }
            return Wav.Encode(compact);
        }
        finally{Array.Clear(compact);}
    }

    // A start on a splice belongs to the next interval, an end to the preceding interval.
    public static RecordedTranscript RestoreTimes(RecordedTranscript result,RecordingRange[] ranges)
    {
        if(ranges.Length<2||result.Words is not {Length:>0})return result;
        double Position(double seconds,bool end)
        {
            var at=seconds*Vad.Rate;
            for(var i=0;i<ranges.Length;i++)
            {
                var range=ranges[i];
                if(i==ranges.Length-1||at<range.Length||end&&at==range.Length)
                    return (range.Start-ranges[0].Start+at)/Vad.Rate;
                at-=range.Length;
            }
            throw new InvalidOperationException();
        }
        return result with{Words=result.Words.Select(w=>w with{
            Start=Position(w.Start,false),End=Position(w.End,w.End>w.Start)
        }).ToArray()};
    }
}

/// <summary>Keep speech confirmed by Silero, with context on either side of long pauses.</summary>
internal sealed class RecordingSilenceFilter(ISpeechProbability model,SessionCounters? counters) : IDisposable
{
    private const float MinProbability=.20f;
    private const int MinSpeech=3*Silero.Samples; // 96 ms of captured audio, excluding zero padding.
    private const int Padding=Vad.Rate*4/5;
    private const int MinPause=2*Vad.Rate;
    private readonly short[] block=new short[Silero.Samples];
    private readonly List<(long Start,long End)> activity=new();
    private int fill,onsetSamples;

    public void Push(ReadOnlySpan<short> pcm,long start)
    {
        while(!pcm.IsEmpty)
        {
            var take=Math.Min(block.Length-fill,pcm.Length);
            pcm[..take].CopyTo(block.AsSpan(fill));
            fill+=take;start+=take;pcm=pcm[take..];
            if(fill==block.Length)Inspect(start);
        }
    }

    private void Inspect(long end)
    {
        if(fill==0)return;
        try
        {
            // An incomplete block is zero-padded for Silero only. Never pad the uploaded WAV.
            var probability=model.Predict(block);
            if(!float.IsFinite(probability)||probability is <0 or >1)throw new InvalidDataException();
            if(probability<MinProbability){onsetSamples=0;return;}

            // Carry a possible onset across windows. Count and retain it once, when confirmed.
            var voiced=fill;
            if(onsetSamples<MinSpeech)
            {
                onsetSamples+=fill;
                if(onsetSamples<MinSpeech)return;
                voiced=onsetSamples;
            }
            counters?.Speech(voiced);
            var start=end-voiced;
            if(activity.Count>0&&start-activity[^1].End<MinPause)
                activity[^1]=(activity[^1].Start,end);
            else activity.Add((start,end));
        }
        finally{Array.Clear(block);fill=0;}
    }

    public RecordingRange[] FinishWindow(long start,long end,long previousEnd)
    {
        Inspect(end);
        if(activity.Count==0||activity[^1].End<=previousEnd)return [];
        var ranges=new List<RecordingRange>();
        foreach(var (from,to) in activity)
        {
            var left=from-start<MinPause?start:from-Padding;
            var right=end-to<MinPause?end:to+Padding;
            if(right>left)ranges.Add(new((int)(left-start),(int)(right-start)));
        }
        return ranges.ToArray();
    }

    public void RetainFrom(long start)
    {
        activity.RemoveAll(a=>a.End<=start);
    }

    public void Reset()
    {
        activity.Clear();Array.Clear(block);fill=onsetSamples=0;model.Reset();
    }
    public void Dispose(){Array.Clear(block);activity.Clear();model.Dispose();}
}
