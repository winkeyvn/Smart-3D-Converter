using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

internal static partial class ZtlEngine {
    // Only learns metadata changes from a matched native pair. Geometry is never a learning target.
    static string KnowledgeDir {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SmartSPPConverter","ZTLKnowledge_v1");}}
    static string SeedDir {get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"knowledge");}}
    static string RuleId(string key){using(var h=SHA256.Create())return BytesHex(h.ComputeHash(Encoding.UTF8.GetBytes(key)));}
    static bool DescriptorPadding(byte[] b,int p,int year,bool final){
        if(Same(b,p,FF))return true;
        // New observed 2027 variant: eight zero bytes at the identical descriptor slot.
        // Accept only at a grammatical boundary, never search for arbitrary zero runs.
        return year==2027&&Same(b,p,new byte[8])&&((final&&p+8==b.Length)||Same(b,p+9,Hex("0b000000")));
    }
    static int AdaptiveNestedDescriptor(Stream s,Node n,int year,Gap g,List<Edit> edits,Dictionary<string,int> changes){
        // One standalone descriptor using the same exact grammar as the root table.
        // The entire descriptor survives; only the observed version slot is removed.
        DirectNeed(year==2027&&g.Length>=27&&g.Length<=4096,s,n,year,"Unknown nested tool table.");
        var b=ReadAt(s,g.Pos,(int)g.Length);
        int end=Array.IndexOf(b,(byte)0,13);
        DirectNeed(Same(b,0,Hex("000b000000"))&&b[12]==0&&end>=13&&end+14==b.Length&&DescriptorPadding(b,end+6,year,true),s,n,year,"Unknown nested descriptor grammar.");
        Del(edits,g.Pos+end+6,8);Count(changes,"nested_descriptor_slot_experimental");return 8;
    }
    static Dictionary<string,object> AdaptiveLayout(Stream s,Node n){
        var d=RecordLayout(s,n);var g=Gaps(n);
        d["gap_hex_prefix"]=g.Take(129).Select(x=>BytesHex(ReadAt(s,x.Pos,(int)Math.Min(512,x.Length)))).ToArray();return d;
    }
    static object AdaptiveContext(Stream s,Node n){
        return new Dictionary<string,object>{{"record",AdaptiveLayout(s,n)},
            {"parent",n.Parent==null?null:AdaptiveLayout(s,n.Parent)},
            {"children",n.Children.Where(c=>c.Children.Count>0).Take(20).Select(c=>AdaptiveLayout(s,c)).ToArray()}};
    }
    static void SaveAdaptiveObservation(Dictionary<string,object> d){
        // No file payload or names in automatic observations. Record a structural fingerprint only.
        try{
            var ty=d.ContainsKey("child_types")?(int[])d["child_types"]:new int[0];
            var gl=d.ContainsKey("gap_lengths")?(long[])d["gap_lengths"]:new long[0];
            string signature=String.Join("|",new[]{Convert.ToString(d["stage_source"]),Convert.ToString(d.ContainsKey("record_type")?d["record_type"]:-1),Convert.ToString(d.ContainsKey("parent_type")?d["parent_type"]:-1),String.Join(",",ty),String.Join(",",gl),Convert.ToString(d["stage_error"])});
            string dir=Path.Combine(KnowledgeDir,"observations");Directory.CreateDirectory(dir);
            string path=Path.Combine(dir,RuleId(signature)+".txt");
            if(!File.Exists(path))using(var w=new StreamWriter(new FileStream(path,FileMode.CreateNew)))w.WriteLine(signature);
            d["adaptive_observation"]=RuleId(signature);d["adaptive_state"]="observed_not_learned";
        }catch(Exception e){d["adaptive_observation_error"]=e.Message;}
    }
    static bool LearnableMesh(Node n,int year){
        return n.Parent!=null&&n.Parent.Type==(year==2020?11:ToolRole(year))&&n.Parent.Children.Count>=3&&n.Parent.Children[2]==n
            &&n.Children.Count>=5&&n.Children.Count<=32&&n.Children.Take(5).Select(c=>c.Type).SequenceEqual(new[]{2,13,4,13,4})
            &&n.Children.All(c=>new[]{1,2,4,10,12,13}.Contains(c.Type)&&(c.Type!=13||c.Children.Count==0));
    }
    static string GapKey(Stream s,List<Gap> g,int start){
        return String.Join(",",g.Skip(start).Select(x=>BytesHex(ReadAt(s,x.Pos,(int)x.Length))));
    }
    static string MeshKey(Stream s,Node n,int year,List<Gap> g){
        return year+"|"+String.Join(",",n.Children.Select(c=>c.Type))+"|"+GapKey(s,g,1);
    }
    // Return deletion runs only if target is identical except for zero deletions.
    // Greedy within runs of zeros is unambiguous at the byte-sequence level.
    static List<int[]> ZeroCuts(byte[] src,byte[] dst){
        var cuts=new List<int[]>();int i=0,j=0;
        while(i<src.Length){
            if(j<dst.Length&&src[i]==dst[j]){i++;j++;continue;}
            if(src[i]!=0)return null;
            int p=i;while(i<src.Length&&src[i]==0&&(j>=dst.Length||dst[j]!=0))i++;
            if(i==p)return null;cuts.Add(new[]{p,i-p});
        }
        return j==dst.Length?cuts:null;
    }
    static bool ValidateRule(string key,string target,int year,List<Gap> g,Stream s,Node n,List<Edit> edits){
        string[] dst=target.Split(',');if(dst.Length!=g.Count-1)return false;
        var pending=new List<Edit>();int count=0;
        try{
            for(int i=1;i<g.Count;i++){
                if(dst[i-1].Length%2!=0||dst[i-1].Length>1024)return false;
                var a=ReadAt(s,g[i].Pos,(int)g[i].Length);var b=Hex(dst[i-1]);var cuts=ZeroCuts(a,b);if(cuts==null)return false;
                // The initial four base gaps must remain unchanged.
                if(i<5&&cuts.Count!=0)return false;
                foreach(var cut in cuts){pending.Add(new Edit(g[i].Pos+cut[0],cut[1],new byte[0]));count+=cut[1];}
            }
        }catch(FormatException){return false;}
        if(count!=(year==2027?11:7))return false;
        if(edits!=null)edits.AddRange(pending);return true;
    }
    static bool ApplyLearnedMesh(Stream s,Node n,int year,List<Gap> g,List<Edit> edits,Dictionary<string,int> changes){
        if(!LearnableMesh(n,year)||g.Skip(1).Any(x=>x.Length>512))return false;
        string key=MeshKey(s,n,year,g),id=RuleId(key),target=null;
        foreach(string root in new[]{SeedDir,Path.Combine(KnowledgeDir,"rules")}){
            string path=Path.Combine(root,id+".rule");if(!File.Exists(path))continue;
            if(new FileInfo(path).Length>65536)throw DirectFailure(s,n,year,"Adaptive rule exceeds limit.");
            string[] lines=File.ReadAllLines(path);if(lines.Length!=3||lines[0]!="ZTL-PAIR-RULE-1"||lines[1]!=key||target!=null&&target!=lines[2])
                throw DirectFailure(s,n,year,"Invalid or conflicting adaptive rule.");
            target=lines[2];
        }
        if(target==null)return false;
        if(!ValidateRule(key,target,year,g,s,n,edits))throw DirectFailure(s,n,year,"Unsafe adaptive rule rejected.");
        Count(changes,"adaptive_native_pair_rule");return true;
    }
    static bool PrefixMatchesNative(Stream a,Node x,Stream b,Node y,int year){
        var ga=Gaps(x);var gb=Gaps(y);int shift=year==2027?45:0;
        if(ga[0].Length!=(year==2027?465:year==2023?420:412)||gb[0].Length!=384)return false;
        var source=ReadAt(a,ga[0].Pos,(int)ga[0].Length);var dst=ReadAt(b,gb[0].Pos,384);
        if(!Same(source,shift+128,Legacy2021Ext24)&&!Same(source,shift+128,Legacy2021Ext24FlagZero))return false;
        if(!Same(source,shift+260,Legacy2021Ext4))return false;
        if(year==2027||year==2023)if(!Same(source,shift+364,Legacy2023Ext8))return false;
        var keep=new List<byte>();for(int i=shift;i<source.Length;i++){
            int k=i-shift;if(k>=128&&k<152||k>=260&&k<264||(year==2027||year==2023)&&k>=364&&k<372)continue;keep.Add(source[i]);
        }
        return keep.SequenceEqual(dst);
    }
    internal static string LearnNativePair(string newer,string older,Func<bool> stop,string destination=null){
        using(var a=Open(newer))using(var b=Open(older)){
            int year=Version(a);Need((year==2027||year==2023||year==2022)&&Version(b)==2020,"Use a native 2027/2023/2022 source and its native 2020 counterpart.");
            var ta=Parse(newer,a,stop);var tb=Parse(older,b,stop);
            var aa=ta.Flat.Where(x=>x.Type==MeshRole(year)).ToList();var bb=tb.Flat.Where(x=>x.Type==75).ToList();
            Need(aa.Count==bb.Count,"Native pair mesh counts differ.");
            var proposals=new Dictionary<string,string>();var conflicts=new HashSet<string>();int checkedMeshes=0,skipped=0;
            var buf1=new byte[65536];var buf2=new byte[65536];
            for(int i=0;i<aa.Count;i++){
                Cancel(stop);var x=aa[i];var y=bb[i];var gx=Gaps(x);var gy=Gaps(y);
                if(!LearnableMesh(x,year)||!LearnableMesh(y,2020)||!x.Children.Select(c=>c.Type).SequenceEqual(y.Children.Select(c=>c.Type))||
                   gx.Skip(1).Concat(gy.Skip(1)).Any(g=>g.Length>512)||!PrefixMatchesNative(a,x,b,y,year)){skipped++;continue;}
                bool match=true;
                for(int k=0;k<x.Children.Count;k++){
                    var c=x.Children[k];var d=y.Children[k];if(c.Size!=d.Size){match=false;break;}
                    a.Position=c.Pos;b.Position=d.Pos;if(CompareExact(a,b,c.Size,buf1,buf2,stop)>=0){match=false;break;}
                }
                if(!match){skipped++;continue;}
                string key=MeshKey(a,x,year,gx),t=GapKey(b,gy,1);
                if(!ValidateRule(key,t,year,gx,a,x,null)){skipped++;continue;}
                checkedMeshes++;string prev;
                if(proposals.TryGetValue(key,out prev)&&prev!=t){conflicts.Add(key);continue;}
                proposals[key]=t;
            }
            Cancel(stop);string dir=destination??Path.Combine(KnowledgeDir,"rules");Directory.CreateDirectory(dir);
            int added=0,existing=0;
            foreach(var kv in proposals){
                if(conflicts.Contains(kv.Key))continue;
                string id=RuleId(kv.Key),path=Path.Combine(dir,id+".rule"),value="ZTL-PAIR-RULE-1\n"+kv.Key+"\n"+kv.Value+"\n";
                string seed=Path.Combine(SeedDir,id+".rule");if(File.Exists(seed)&&File.ReadAllText(seed).Replace("\r\n","\n")!=value){conflicts.Add(kv.Key);continue;}
                if(File.Exists(path)){if(File.ReadAllText(path).Replace("\r\n","\n")==value)existing++;else conflicts.Add(kv.Key);continue;}
                string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                try{File.WriteAllText(temp,value,new UTF8Encoding(false));File.Move(temp,path);added++;}finally{if(File.Exists(temp))File.Delete(temp);}
            }
            return "Matched meshes: "+checkedMeshes+" | Skipped: "+skipped+" | New rules: "+added+" | Existing: "+existing+" | Conflicts: "+conflicts.Count;
        }
    }
}
