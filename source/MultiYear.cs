using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

internal static partial class ZtlEngine {
    // Header only selects a route. Never infer a version from the filename.
    static int ReadBuild(byte[] b,int start) {
        int year=0;
        for(int i=start;i<start+4;i++){if(b[i]<48||b[i]>57)return 0;year=10*year+b[i]-48;}
        return year;
    }
    static int ProbeHeader(byte[] b){
        if(!Same(b,0,Encoding.ASCII.GetBytes("ZBrush File.Copyright 1977-"))||
           !Same(b,76,Hex("4c545a00"))||b[80]<240||b[80]>241||b[81]!=3||b[82]!=0||b[83]!=0)return 0;
        int year=ReadBuild(b,27),build=ReadBuild(b,84);
        if(build>=2021&&build<=2027)year=build;
        if(year<2021||year>2026)return 0;
        return Same(b,31,Encoding.ASCII.GetBytes(".MAXON"))||Same(b,31,Encoding.ASCII.GetBytes(".PIXOL"))?year:0;
    }
    static bool MidYear(int year){return year>=2024&&year<=2026;}
    static List<Node> ToolTable(Tree t,out int first){
        var top=t.Roots[3];
        Need(top.Children.Count==3&&top.Children[0].Type==12&&top.Children[1].Type==10,"No ZTL tool table.");
        var root=top.Children[2];first=4;
        while(first<root.Children.Count&&root.Children[first].Type==2)first++;
        Need(first<=32&&root.Children.Count>=first&&(root.Children.Count-first)%3==0,"Invalid SubTool table.");
        var list=new List<Node>{root};
        for(int i=first;i<root.Children.Count;i+=3){
            Need(root.Children[i].Type==12&&root.Children[i+1].Type==10,"Missing SubTool record.");
            list.Add(root.Children[i+2]);
        }
        foreach(var tool in list){
            var c=tool.Children;
            Need(tool.Type>=11&&tool.Type<=15&&c.Count>=3&&c[0].Type==13&&c[1].Type==1&&c[2].Type>=75&&c[2].Type<=93&&(c.Count==3||c[3].Type==19)&&Gaps(tool)[0].Length==25,"Unrecognized SubTool container.");
            if(tool!=root)Need(c.Count<=32&&c.Skip(4).All(x=>x.Type==2),"Unexpected nested SubTool table.");
        }
        return list;
    }
    static void SetRecord(List<Edit> edits,Node node,int type,long delta){
        long size=node.Size-delta;Need(size>=14&&size<=uint.MaxValue,"Rebuilt record too large.");
        edits.Add(new Edit(node.Pos+4,6,BitConverter.GetBytes((ushort)type).Concat(BitConverter.GetBytes((uint)size)).ToArray()));
    }
    static int PrefixShift(byte[] prefix){
        // A leading identifier may move the three legacy fields together.
        for(int i=0;i<=Math.Min(96,prefix.Length-412);i++){
            if((Same(prefix,i+128,Legacy2021Ext24)||Same(prefix,i+128,Legacy2021Ext24FlagZero))&&Same(prefix,i+260,Legacy2021Ext4))return i;
        }
        if(prefix.Length==412||prefix.Length==420)return 0;
        Guid id;
        if(prefix.Length==465&&Guid.TryParseExact(Encoding.ASCII.GetString(prefix,0,36),"D",out id))return 45;
        return -1;
    }
    static long AdaptMesh(Stream s,Node mesh,Node root,int index,List<Edit> edits,List<string> losses,Dictionary<string,int> counts,Func<bool> stop,bool recover){
        var c=mesh.Children;var g=Gaps(mesh);
        Need(c.Count>=5&&c.Take(5).Select(n=>n.Type).SequenceEqual(new[]{2,13,4,13,4})&&
            g[0].Length>=412&&g[0].Length<=516&&g[1].Length==1&&g[2].Length==0&&g[3].Length==1&&g[4].Length==0,"No primary Mesh geometry at SubTool "+index);
        int profile=g[0].Length==465?2027:g[0].Length==420?2023:g[0].Length==412?2022:0;
        if(profile!=0){
            int actual=mesh.Type;
            // Layer snapshots use the same mesh revision as the live SubTool.
            var group=new List<Node>{mesh};
            for(int k=0;k<group.Count;k++){
                foreach(var layer in group[k].Children.Where(x=>x.Type==3))
                    group.AddRange(layer.Children.Where(x=>x.Type==actual));
            }
            var plan=new List<Edit>();var local=new Dictionary<string,int>();
            try{
                foreach(var part in group)part.Type=MeshRole(profile);
                long delta=DirectNode(s,mesh,profile,root,new HashSet<Node>(),plan,local,stop);
                edits.AddRange(plan);foreach(var kv in local)counts[kv.Key]=CountOf(counts,kv.Key)+kv.Value;
                return delta;
            }catch(InvalidDataException){if(!recover)throw;}
            finally{foreach(var part in group)part.Type=actual;}
        }
        Need(recover,"Enable recovery for unfamiliar Mesh metadata.");
        var prefix=ReadAt(s,mesh.Start,(int)g[0].Length);
        int shift=PrefixShift(prefix);
        Need(shift>=0,"Could not locate Mesh metadata.");
        var canonical=prefix.Skip(shift).Take(412).ToList();
        if(prefix.Length-shift>=420&&Same(prefix,shift+364,Legacy2023Ext8))
            canonical=prefix.Skip(shift).Take(420).Where((v,i)=>i<364||i>=372).ToList();
        canonical.RemoveRange(260,4);canonical.RemoveRange(128,24);
        Need(canonical.Count==384,"Mesh prefix could not be normalized.");
        edits.Add(new Edit(mesh.Start,prefix.Length,canonical.ToArray()));
        int keep=BufferEnd(s,mesh,g);
        long used=g.Skip(5).Take(keep-5).Sum(x=>x.Length);
        Need(used<=40,"Too many Mesh buffers to normalize.");
        long start=c[keep-1].EndPos;var tail=new byte[41-(int)used];
        if(keep==c.Count&&g.Last().Length>=tail.Length)
            tail=ReadAt(s,mesh.Limit-tail.Length,tail.Length);
        edits.Add(new Edit(start,mesh.Limit-start,tail));
        long removed=prefix.Length-384+mesh.Limit-start-tail.Length;
        SetRecord(edits,mesh,75,removed);
        losses.Add("#"+index+" Mesh metadata rebuilt; omitted types ["+String.Join(",",c.Skip(keep).Take(32).Select(x=>x.Type))+"]");
        Count(counts,"mesh_to_75");return removed;
    }
    // Reuse the established descriptor grammar. The number of metadata children
    // varies independently of the Mesh revision, so normalize just the view.
    static void TableEdits(Stream s,Node root,int first,int count,List<Edit> edits,List<string> losses,Func<bool> stop,bool recover){
        var gaps=Gaps(root);var start=gaps[first];
        bool shortPrefix=start.Length>=5&&(At(s,start,0,Hex("000b000000"))||(first>4&&At(s,start,0,new byte[5])));
        int grammar=shortPrefix?2027:2023;
        if(root.Type==11&&first==4&&start.Length>=8&&At(s,start,0,new byte[4]))return;
        var adjusted=new List<Edit>();
        try{
            DirectRootDescriptors(s,root,grammar,adjusted,new Dictionary<string,int>(),stop,first);
            edits.AddRange(adjusted);
            if(shortPrefix)edits.Add(new Edit(start.Pos,0,new byte[3]));
        }catch(InvalidDataException){
            if(!recover)throw;
            int active=BitConverter.ToInt32(ReadAt(s,root.Start+12,4),0);
            Need(active>=0&&active<count,"Unknown SubTool index.");
            int number=0;
            for(int i=first;i<gaps.Count;i++){
                var b=new List<byte>();
                if(i==first)b.AddRange(Hex("000000000b000000"));
                if((i-first)%3==0){
                    int slot=(i-first)/3,n=(slot==0?0:1)+(slot==active?1:0);
                    for(int k=0;k<n;k++){
                        b.AddRange(Hex("11000000ffffff00"));b.AddRange(Encoding.ASCII.GetBytes("Recovered_"+(++number).ToString("D3")));
                        b.AddRange(new byte[6]);if(number<count)b.AddRange(Hex("000b000000"));
                    }
                }
                if(gaps[i].Length!=0||b.Count!=0)edits.Add(new Edit(gaps[i].Pos,gaps[i].Length,b.ToArray()));
            }
            Need(number==count,"Invalid descriptor count.");losses.Add("SubTool names rebuilt and folders flattened");
        }
    }
    static StageReport MultiYear2020(string src,string dst,int year,Report report,Func<bool> stop,bool recover){
        bool owned=false;
        try{using(var s=Open(src)){
            var t=Parse(src,s,stop);int first;var tools=ToolTable(t,out first);var root=tools[0];
            var losses=new List<string>();var changes=new Dictionary<string,int>();
            var edits=new List<Edit>{new Edit(0,92,Headers[2020])};
            long total=0;
            for(int i=tools.Count-1;i>=0;i--){
                Cancel(stop);var n=tools[i];var g=Gaps(n);int last=i==0?first:n.Children.Count;
                Need(g[1].Length==0&&g[2].Length==0&&(last==3||g[3].Length==0),"Unsupported inner wrapper.");
                var local=new List<Edit>();
                AdaptMesh(s,n.Children[2],root,i+1,local,losses,changes,stop,recover);
                if(last>=4){
                    var texture=n.Children[3];
                    var plan=new List<Edit>();
                    try{
                        DirectNode(s,texture,2023,root,new HashSet<Node>(),plan,changes,stop);
                        local.AddRange(plan);
                    }catch(InvalidDataException){
                        if(!recover)throw;
                        // Nested tools can omit this list. Keep a root list if its
                        // layout is readable but the extension values are unfamiliar.
                        var tg=Gaps(texture);
                        if(tg[0].Length>=4&&texture.Children.Count>=2&&texture.Children.Count%2==0&&
                           texture.Children.Select((c,k)=>c.Type==(k%2==0?13:4)).All(x=>x)){
                            local.Add(new Edit(texture.Start,4,new byte[0]));SetRecord(local,texture,18,4);
                            losses.Add("#"+(i+1)+" experimental texture list conversion");
                        }else{
                            Need(i>0,"No usable root texture list.");
                            local.Add(new Edit(texture.Pos,texture.Size,new byte[0]));
                            losses.Add("#"+(i+1)+" optional texture list removed");
                        }
                    }
                }
                if(last>4){
                    if(!(g[4].Length==7&&At(s,g[4],0,Hex("00000003000000"))&&g.Skip(5).Take(last-5).All(v=>v.Length==0))){
                        Need(recover,"Unexpected SubTool wrapper data.");losses.Add("#"+(i+1)+" wrapper metadata reset");
                    }
                    for(int j=4;j<last;j++){
                        var v=n.Children[j];
                        Need(v.Type==2&&v.Children.Count==0,"Unexpected SubTool metadata.");
                        if(v.Size!=22||!Same(ReadAt(s,v.Start,8),0,Hex("ffffffff00000000"))){
                            Need(recover,"Non-default wrapper metadata.");losses.Add("#"+(i+1)+" optional field "+j);
                        }
                    }
                    long p=n.Children[3].EndPos;
                    local.Add(new Edit(p,n.Children[last-1].EndPos-p,new byte[0]));
                    changes["wrapper_fields_removed"]=CountOf(changes,"wrapper_fields_removed")+last-4;
                }
                if(i==0)TableEdits(s,n,first,tools.Count,local,losses,stop,recover);
                else if(!FlagGap(s,g[last],3,-1)){
                    if(g[last].Length!=0){Need(recover,"Nested tool metadata.");losses.Add("#"+(i+1)+" nested descriptor reset");}
                    local.Add(new Edit(g[last].Pos,g[last].Length,new byte[3]));
                }
                long delta=local.Sum(e=>e.Length-e.Data.Length);total+=delta;
                SetRecord(local,n,11,i==0?total:delta);edits.AddRange(local);
            }
            SetRecord(edits,t.Roots[3],1004,total);
            var ordered=edits.OrderBy(e=>e.Pos).ThenBy(e=>e.Length).ToList();
            s.Position=0;
            using(var w=new FileStream(dst,FileMode.CreateNew,FileAccess.Write,FileShare.None,Chunk,FileOptions.SequentialScan)){
                owned=true;var buf=new byte[Chunk];
                foreach(var e in ordered){Copy(s,w,e.Pos-s.Position,buf,stop);s.Position+=e.Length;w.Write(e.Data,0,e.Data.Length);}
                Copy(s,w,s.Length-s.Position,buf,stop);
            }
            using(var o=Open(dst)){
                var result=Parse(dst,o,stop);
                Need(result.Version==2020&&o.Length==s.Length-total,"Invalid target structure.");
                var output=PrimaryMeshes(result,2020);
                Need(output.Count==tools.Count,"SubTool count changed.");
                var a=new byte[65536];var b=new byte[65536];
                int matched=0;
                for(int i=0;i<tools.Count;i++){
                    var mesh=tools[i].Children[2];int end=BufferEnd(s,mesh,Gaps(mesh));
                    Need(output[i].Children.Count>=end,"Missing Mesh buffers.");
                    for(int j=0;j<end;j++){
                        var old=mesh.Children[j];var after=output[i].Children[j];s.Position=old.Pos;o.Position=after.Pos;
                        Need(old.Size==after.Size&&CompareExact(s,o,old.Size,a,b,stop)<0,"Primary Mesh data mismatch.");matched++;
                    }
                }
                changes["verified_primary_records"]=matched;changes["subtool_container_to_11"]=tools.Count;
                changes["source_mesh_type"]=root.Children[2].Type;changes["source_tool_type"]=root.Type;
                if(losses.Count>0){report.forced=true;report.recovery_omissions=losses;}
                report.experimental=true;
                report.verification="Experimental 2020 reconstruction. Primary Mesh records compared byte-for-byte. Check SubTools and appearance in ZBrush.";
                return new StageReport{source=year,target=2020,mesh_groups=output.Count,record_count=result.Flat.Count,changes=changes};
            }
        }}catch{if(owned)try{File.Delete(dst);}catch{}throw;}
    }
}
