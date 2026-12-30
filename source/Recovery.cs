using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

internal static partial class ZtlEngine {
    static List<Node> PrimaryMeshes(Tree t,int year){
        var root=t.Roots[3].Children.Last();
        int first=year==2027?9:4;
        var list=new List<Node>{root.Children[2]};
        for(int i=first+2;i<root.Children.Count;i+=3)list.Add(root.Children[i].Children[2]);
        Need(list.All(x=>x.Type==(year==2027?93:75)),"Primary mesh table mismatch.");
        return list;
    }
    static bool FlagGap(Stream s,Gap g,int length,int flag){
        if(g.Length!=length)return false;
        var bytes=new byte[length];if(flag>=0)bytes[flag]=1;
        return At(s,g,0,bytes);
    }
    // Project only known extension layouts onto the matching shorter mesh layout.
    // No scanning for inferred offsets, no replacement of the five base records.
    static Edit RecoveryEdit(Stream s,Node m,out string reason){
        reason=null;var g=Gaps(m);var c=m.Children;
        int keep,tail;
        if(Types(m,2,13,4,13,4,15)||Types(m,2,13,4,13,4,13,3,15)||Types(m,2,13,4,13,4,13,4,13,3,15)){
            Node x=c.Last();var a=Gaps(x);
            bool shortForm=Types(x,10)&&Lens(a,97,4)&&FlagGap(s,a[1],4,-1);
            bool longForm=Types(x,10,1,12,1,10)&&Lens(a,97,4,0,0,0,21)&&FlagGap(s,a[1],4,0)&&FlagGap(s,a[5],21,-1);
            keep=c.Count-1;int before=keep==5?42:29;
            if(!(shortForm||longForm)||!FlagGap(s,g[keep],before,before-5)||!FlagGap(s,g.Last(),14,-1))return null;
            tail=before+10;reason="Type 15";
        }else if(Types(m,2,13,4,13,4,12,1,10,12,1,10)&&Lens(g,465,1,0,1,0,35,0,0,2,0,0,15)
             &&FlagGap(s,g[5],35,34)&&FlagGap(s,g[8],2,1)&&FlagGap(s,g[11],15,-1)){
            keep=8;tail=17;reason="2nd map (12/1/10)";
        }else if(Types(m,2,13,4,13,4,13,1,93,19)&&Lens(g,465,1,0,1,0,21,0,0,0,31)
             &&FlagGap(s,g[5],21,20)&&FlagGap(s,g[9],31,-1)
             &&Types(c[7],2,13,4,13,4,13,4,13,4)&&Lens(Gaps(c[7]),465,1,0,1,0,2,0,1,0,49)
             &&FlagGap(s,Gaps(c[7])[5],2,1)&&FlagGap(s,Gaps(c[7])[7],1,0)&&FlagGap(s,Gaps(c[7])[9],49,-1)){
            keep=5;tail=52;reason="Embedded mesh (13/1/93/19)";
        }else return null;
        long start=c[keep-1].EndPos;
        return new Edit(start,m.Limit-start,new byte[tail]);
    }
    // A pair of data buffers is not disposable, even when its role is unknown.
    static int BufferEnd(Stream s,Node n,List<Gap> g){
        int i=5;
        while(i+1<n.Children.Count && n.Children[i].Type==13 && n.Children[i+1].Type==4){
            var tag=n.Children[i];var block=n.Children[i+1];
            if(tag.Size!=16||tag.Children.Count!=0||block.Children.Count!=1||block.Children[0].Type!=6||
               g[i].Length<1||g[i].Length>4||g[i+1].Length!=0||
               !FlagGap(s,g[i],(int)g[i].Length,(int)g[i].Length-1))break;
            i+=2;
        }
        return i;
    }
    static bool ExtraBuffers(Stream s,Node m,List<Gap> g){
        if(m.Children.Count<7||m.Children.Count>13||BufferEnd(s,m,g)!=m.Children.Count)return false;
        return g.Skip(5).Sum(a=>a.Length)==52 && g.Last().Length>=48 && At(s,g.Last(),0,new byte[11]);
    }
    // Keep the longest understood prefix. Only remove whole records past its boundary.
    static bool MayContainGeometry(Node root){
        var todo=new Stack<Node>();todo.Push(root);
        while(todo.Count>0){
            var n=todo.Pop();
            if(n.Type==4||n.Type==6||n.Type==93||n.Type==3||n.Type==1004)return true;
            foreach(var child in n.Children)todo.Push(child);
        }
        return false;
    }
    static Edit ProjectTail(Stream s,Node m,out string reason){
        reason=null;
        var c=m.Children;var g=Gaps(m);
        if(c.Count<=5||!c.Take(5).Select(x=>x.Type).SequenceEqual(new[]{2,13,4,13,4})||
           g[0].Length!=465||g[1].Length!=1||g[2].Length!=0||g[3].Length!=1||g[4].Length!=0)return null;
        for(int j=2;j<=4;j+=2)if(c[j].Children.Count!=1||c[j].Children[0].Type!=6)return null;
        int keep=BufferEnd(s,m,g);
        long used=g.Skip(5).Take(keep-5).Sum(x=>x.Length);
        if(used>4)return null;
        if(keep+1<c.Count && (keep==5||keep==7&&used==4) && c[keep].Type==13 && c[keep+1].Type==3 &&
           IsLayerGroup(c[keep+1],2027)&&g[keep].Length==13-used&&g[keep+1].Length==0){
            keep+=2;used=13;
        }else if(keep+2<c.Count && (keep==5||keep==7&&used==4)&&c[keep].Type==12&&c[keep+1].Type==1&&c[keep+2].Type==10&&
            g[keep].Length==35-used&&g[keep+1].Length==0&&g[keep+2].Length==0){
            keep+=3;used=35;
        }
        if(keep==c.Count)return null;
        // No guesswork about unclassified geometry or additional tool containers.
        if(c.Skip(keep).Any(MayContainGeometry))return null;
        if(c.Skip(keep).Any(x=>x.Type==15&&x.Children.Any(y=>y.Type==93)))return null;
        int tail=52-(int)used;long start=c[keep-1].EndPos;
        if(m.Limit-start<tail||g.Skip(keep).Any(x=>x.Length>512))return null;
        byte[] replacement=new byte[tail];
        // Keep the trailing legacy fields when the extension is behind a single presence flag.
        if(g.Last().Length==12&&tail>=12&&g[keep].Length==tail-12&&
           FlagGap(s,g[keep],tail-12,tail-13))
            Array.Copy(ReadAt(s,g.Last().Pos,12),0,replacement,tail-12,12);
        reason="Optional records ["+String.Join(",",c.Skip(keep).Take(24).Select(x=>x.Type))+"]";
        return new Edit(start,m.Limit-start,replacement);
    }
    // Last resort. Normalize the failed primary only. Reuse the regular writer and verifier.
    static void Account(Node n,long amount,Dictionary<Node,long> sizes){
        if(amount==0)return;
        for(Node p=n;p!=null;p=p.Parent){long old;sizes.TryGetValue(p,out old);sizes[p]=old+amount;}
    }
    static void ForceTools(Stream s,Tree t,List<Edit> edits,Dictionary<Node,long> sizes,List<string> entries,Func<bool> stop){
        var root=t.Roots[3].Children.Last();
        Need(DirectToolShape(root,2027,true),"Cannot locate primary SubTool table.");
        var tools=new List<Node>{root};
        for(int j=11;j<root.Children.Count;j+=3)tools.Add(root.Children[j]);
        for(int k=0;k<tools.Count;k++){
            var n=tools[k];Cancel(stop);
            Need(DirectToolShape(n,2027,n==root),"Incomplete primary SubTool.");
            var g=Gaps(n);
            for(int i=4;i<9;i++){
                var c=n.Children[i];
                if(c.Size==22&&c.Children.Count==0&&!Same(ReadAt(s,c.Start,8),0,Hex("ffffffff00000000"))){
                    edits.Add(new Edit(c.Start,8,Hex("ffffffff00000000")));
                    entries.Add("#"+(k+1)+" reset optional wrapper field "+i);
                }
            }
            if(n!=root&&g[9].Length>0){
                try{AdaptiveNestedDescriptor(s,n,2027,g[9],new List<Edit>(),new Dictionary<string,int>());}
                catch(InvalidDataException){
                    Del(edits,g[9].Pos,g[9].Length);Account(n,g[9].Length,sizes);
                    entries.Add("#"+(k+1)+" nested descriptor removed");
                }
            }
        }
        try{DirectRootDescriptors(s,root,2027,new List<Edit>(),new Dictionary<string,int>(),stop);}
        catch(InvalidDataException){
            var g=Gaps(root);int active=BitConverter.ToInt32(ReadAt(s,root.Start+12,4),0);
            Need(active>=0&&active<tools.Count,"Invalid active SubTool index.");
            var sep=Hex("000b000000");int index=0;
            for(int i=9;i<g.Count;i++){
                var bytes=new List<byte>();
                if(i==9)bytes.AddRange(sep);
                if((i-9)%3==0){
                    int slot=(i-9)/3;
                    int count=slot==0?0:1;
                    if(slot==active)count++;
                    for(int j=0;j<count;j++){
                        bytes.AddRange(Hex("11000000ffffff00"));
                        bytes.AddRange(System.Text.Encoding.ASCII.GetBytes("Recovered_"+(++index).ToString("D3")));
                        bytes.AddRange(new byte[6]);bytes.AddRange(FF);
                        if(index<tools.Count)bytes.AddRange(sep);
                    }
                }
                if(g[i].Length==0&&bytes.Count==0)continue;
                edits.Add(new Edit(g[i].Pos,g[i].Length,bytes.ToArray()));
                Account(root,g[i].Length-bytes.Count,sizes);
            }
            Need(index==tools.Count,"Rebuilt descriptor count mismatch.");
            entries.Add("Rebuilt names and flattened folders for "+index+" SubTools");
        }
    }
    static Edit ForceMesh(Stream s,Node m,Node root,List<Edit> edits,Func<bool> stop,out string reason){
        reason=null;
        try{
            DirectNode(s,m,2027,root,new HashSet<Node>(),new List<Edit>(),new Dictionary<string,int>(),stop);
            return null;
        }catch(InvalidDataException err){reason=err.Message;}
        var c=m.Children;var g=Gaps(m);
        Need(c.Count>=5&&c.Take(5).Select(x=>x.Type).SequenceEqual(new[]{2,13,4,13,4})&&g[0].Length==465,
            "Cannot locate the five primary mesh records.");
        int keep=BufferEnd(s,m,g);
        if(keep>13||g.Skip(5).Take(keep-5).Sum(x=>x.Length)>4)keep=5;
        long consumed=g.Skip(5).Take(keep-5).Sum(x=>x.Length);
        // The following fields are removed by the target writer. Never alter retained prefix bytes.
        int[] offsets={173,305,409};byte[][] fields={Legacy2021Ext24,Legacy2021Ext4,Legacy2023Ext8};
        for(int i=0;i<fields.Length;i++)if(!At(s,g[0],offsets[i],fields[i]))
            edits.Add(new Edit(m.Start+offsets[i],fields[i].Length,fields[i]));
        edits.Add(new Edit(m.Start,45,System.Text.Encoding.ASCII.GetBytes("00000000-0000-0000-0000-000000000000").Concat(new byte[9]).ToArray()));
        long start=c[keep-1].EndPos;
        reason="UNVERIFIED: reset tail; omitted ["+String.Join(",",c.Skip(keep).Take(32).Select(x=>x.Type))+"] / "+reason;
        return new Edit(start,m.Limit-start,new byte[52-(int)consumed]);
    }
    static StageReport Recover2027(string src,string dst,Func<bool> stop,Report report,InvalidDataException original,bool force=false){
        var temp=Path.Combine(Path.GetDirectoryName(dst),".Recovery_"+Guid.NewGuid().ToString("N")+".ztl");
        bool made=false,produced=false;
        try{using(var s=Open(src)){
            var t=Parse(src,s,stop);
            var entries=new List<string>();var edits=new List<Edit>();var sizes=new Dictionary<Node,long>();
            if(force)ForceTools(s,t,edits,sizes,entries,stop);
            var meshes=PrimaryMeshes(t,2027);
            for(int i=0;i<meshes.Count;i++){
                Cancel(stop);Node m=meshes[i];string why;var e=force?ForceMesh(s,m,t.Roots[3].Children.Last(),edits,stop,out why):RecoveryEdit(s,m,out why);
                if(force&&e==null)continue;
                if(e==null){
                    try{DirectMesh(s,m,2027,new List<Edit>(),new Dictionary<string,int>());continue;}
                    catch(InvalidDataException failure){
                        if(!failure.Message.StartsWith("Unknown optional mesh feature"))throw;
                        e=ProjectTail(s,m,out why);if(e==null)continue;
                    }
                }
                edits.Add(e);long amount=e.Length-e.Data.Length;
                entries.Add("#"+(i+1)+" - "+why+" (delta "+(-amount)+" bytes) source_offset="+e.Pos+" source_length="+e.Length);
                Account(m,amount,sizes);
            }
            if(entries.Count==0)throw original;
            foreach(var item in sizes){
                long newSize=item.Key.Size-item.Value;Need(newSize>=14&&newSize<=uint.MaxValue,"Invalid recovery size.");
                edits.Add(new Edit(item.Key.Pos+6,4,BitConverter.GetBytes((uint)newSize)));
            }
            using(var w=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,Chunk,FileOptions.SequentialScan)){
                made=true;s.Position=0;var buf=new byte[Chunk];
                foreach(var edit in edits.OrderBy(e=>e.Pos)){
                    Need(s.Position<=edit.Pos,"Recovery edits overlap.");Copy(s,w,edit.Pos-s.Position,buf,stop);s.Position+=edit.Length;w.Write(edit.Data,0,edit.Data.Length);
                }
                Copy(s,w,s.Length-s.Position,buf,stop);
            }
            var result=Direct2020(temp,dst,2027,stop);produced=true;
            using(var output=Open(dst)){
                var written=PrimaryMeshes(Parse(dst,output,stop),2020);
                Need(written.Count==meshes.Count&&CountOf(result.changes,"subtool_descriptor_count")==meshes.Count,"Recovery SubTool count mismatch.");
                var a=new byte[65536];var b=new byte[65536];
                for(int i=0;i<meshes.Count;i++)for(int j=0;j<(force?5:BufferEnd(s,meshes[i],Gaps(meshes[i])));j++){
                    Need(written[i].Children.Count>j,"Missing mesh buffer.");
                    Node before=meshes[i].Children[j],after=written[i].Children[j];
                    s.Position=before.Pos;output.Position=after.Pos;
                    Need(before.Size==after.Size&&CompareExact(s,output,before.Size,a,b,stop)<0,"Original primary mesh base record changed.");
                }
            }
            result.changes["verified_original_base_records"]=5*meshes.Count;
            result.changes["recovered_primary_meshes"]=entries.Count;
            report.recovery_omissions=entries;report.forced=force;
            report.verification=(force?"UNVERIFIED: possible missing geometry. ":"")+"RECOVERY: listed extensions omitted. Stage counts refer to normalized input. Five base records per primary mesh matched original bytes. Check appearance and maps in ZBrush.";
            return result;
        }}catch{if(produced)try{File.Delete(dst);}catch{}throw;}
        finally{if(made)try{File.Delete(temp);}catch{}}
    }
}
