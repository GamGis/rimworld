using GGLoadDiagnostics.FloorTrace;
int checks=0;
void Check(bool value,string why){checks++;if(!value)throw new Exception(why);}
bool Observe(WallStallWindow window,int tick,int map=1,int job=1,int pos=10,int next=11,int wall=20)
    =>window.Observe(tick,map,job,pos,next,wall);
for(int offset=0;offset<120;offset++){
    var w=new WallStallWindow();
    Check(!Observe(w,offset),"first observation never reports");
    Check(!Observe(w,offset+120),"brief delay ignored");
    Check(Observe(w,offset+240),"persistent same wall reports");
    Check(!Observe(w,offset+360),"cooldown active");
    for(int t=offset+480;t<offset+2040;t+=120)Check(!Observe(w,t),"bounded repeated details");
    Check(Observe(w,offset+2040),"cooldown expires after1800");
    w.Clear();Check(!Observe(w,offset+2160),"candidate cancellation clears window");
    Check(!Observe(w,1),"reload tick rewind starts fresh");
    Check(!Observe(w,121),"reload still waits");Check(Observe(w,241),"reload can report again");
}
for(int key=0;key<5;key++){
    var w=new WallStallWindow();Observe(w,0);Observe(w,120);
    Check(!Observe(w,240,map:key==0?2:1,job:key==1?2:1,pos:key==2?12:10,next:key==3?13:11,wall:key==4?21:20),"new candidate identity restarts interval");
}
var gap=new WallStallWindow();Observe(gap,0);Observe(gap,120);Check(!Observe(gap,1200),"long sampling gap is not sustained evidence");
// A moving pawn never accrues a wall-front stable window.
var moving=new WallStallWindow();for(int i=0;i<1000;i++)Check(!Observe(moving,i*120,pos:i),"position changes suppress false stall");
// Ordinary wall contacts shorter than240 ticks cannot consume the log budget.
var incidental=new WallStallWindow();for(int i=0;i<1000;i++){Check(!Observe(incidental,i*120,wall:i/2),"transient wall contacts ignored");}
Console.WriteLine($"PASS {checks} pure production policy assertions: sustained wall threshold, per-pawn cooldown, all identity changes, cancellation, long gaps, tick rewind and moving/transient false positives.");
Console.WriteLine("Not a real map/pather test. Actual observer wrappers and native snapshot readers are checked separately.");
