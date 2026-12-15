namespace StudyWhisper.Core;

public enum AudioDestination { Discarded, Pending, Sent }
public readonly record struct AudioSpan(long Start,long End,AudioDestination Destination);
public sealed record AudioView(long Earliest,long Start,long End,long Captured,AudioSpan[] Spans);

/// <summary>One capture, in original sample coordinates. No audio or transcript is retained.</summary>
public sealed class AudioTimeline
{
    public const int VisibleSamples=60*Vad.Rate,HistorySamples=15*VisibleSamples;
    private readonly object sync=new();
    private readonly List<(long Start,long End)> sent=new();
    private readonly List<Batch> pending=new();
    private long captured,bufferStart;
    private bool transcribing;
    public long Captured { get { lock(sync)return captured; } }
    public bool Transcribing { get { lock(sync)return transcribing; } }
    public int Waiting { get { lock(sync)return pending.Count; } }

    // Only the samples still held by the detector/window can be part of a future request.
    public void Advance(int received,int buffered)
    {
        lock(sync)
        {
            captured+=received;
            bufferStart=captured-buffered;
            if(sent.Count>0&&sent[0].End<=captured-HistorySamples)
                sent.RemoveAll(r=>r.End<=captured-HistorySamples);
        }
    }

    public sealed class Batch
    {
        internal readonly (long Start,long End)[] Ranges;
        private readonly AudioTimeline timeline;
        internal Batch(AudioTimeline timeline,(long,long)[] ranges){this.timeline=timeline;Ranges=ranges;}
        internal void Dispatch()=>timeline.Dispatch(this);
        internal void Discard(){lock(timeline.sync)timeline.pending.Remove(this);}
        internal void Finish()=>timeline.Finish(this);
    }

    public Batch Queue(long start,long end)=>Queue([(start,end)]);
    internal Batch Queue(long start,RecordingRange[] ranges)=>
        Queue(ranges.Select(r=>(start+r.Start,start+r.End)).ToArray());
    private Batch Queue((long,long)[] ranges)
    {
        var batch=new Batch(this,ranges);
        lock(sync)pending.Add(batch);
        return batch;
    }
    private void Dispatch(Batch batch)
    {
        lock(sync)
        {
            if(!pending.Remove(batch))return;
            // A window may include the preceding edge or an entire earlier preview.
            foreach(var range in batch.Ranges)
            {
                var (start,end)=range;
                var index=sent.Count;
                while(index>0&&sent[index-1].Start>end)index--;
                while(index>0&&sent[index-1].End>=start)
                {
                    var previous=sent[--index];
                    start=Math.Min(previous.Start,start);end=Math.Max(previous.End,end);
                    sent.RemoveAt(index);
                }
                sent.Insert(index,(start,end));
            }
            transcribing=true;
        }
    }
    private void Finish(Batch batch)
    {
        lock(sync)
        {
            pending.Remove(batch);
            transcribing=false;
        }
    }

    public AudioView Read(long? end=null)
    {
        lock(sync)
        {
            var earliest=Math.Max(0,captured-HistorySamples);
            var right=Math.Clamp(end??captured,Math.Min(captured,earliest+VisibleSamples),captured);
            var left=Math.Max(earliest,right-VisibleSamples);
            // Overlap can be in the next buffer/queue and already sent. Count each instant once.
            var edges=new List<(long At,int Sent,int Pending)>();
            void Include(long from,long to,bool dispatched)
            {
                from=Math.Max(left,from);to=Math.Min(right,to);
                if(from>=to)return;
                edges.Add((from,dispatched?1:0,dispatched?0:1));
                edges.Add((to,dispatched?-1:0,dispatched?0:-1));
            }
            foreach(var range in sent)Include(range.Start,range.End,true);
            foreach(var batch in pending)foreach(var range in batch.Ranges)Include(range.Start,range.End,false);
            Include(bufferStart,captured,false);
            edges.Add((right,0,0));
            edges.Sort((a,b)=>a.At.CompareTo(b.At));
            var spans=new List<AudioSpan>();
            int sentCount=0,pendingCount=0;
            var cursor=left;
            foreach(var edge in edges)
            {
                if(edge.At>cursor)
                {
                    var state=sentCount>0?AudioDestination.Sent:pendingCount>0?AudioDestination.Pending:AudioDestination.Discarded;
                    if(spans.Count>0&&spans[^1].Destination==state)spans[^1]=spans[^1] with{End=edge.At};
                    else spans.Add(new(cursor,edge.At,state));
                }
                cursor=edge.At;sentCount+=edge.Sent;pendingCount+=edge.Pending;
            }
            return new(earliest,left,right,captured,spans.ToArray());
        }
    }
}
