using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

internal static partial class ZtlEngine {
    static readonly Dictionary<int,byte[]> Headers = new Dictionary<int,byte[]> {
        {2020,Hex("5a42727573682046696c652e436f7079726967687420313937372d323032302e5049584f4c4f47494320494e430000000000509cb48481838ef6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f64c545a00f0030000323032302e312e33")},
        {2021,Hex("5a42727573682046696c652e436f7079726967687420313937372d323032312e5049584f4c4f47494320494e43000000000050a9f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f60a4c545a00f0030000323032312e370000")},
        {2022,Hex("5a42727573682046696c652e436f7079726967687420313937372d323032322e5049584f4c4f47494320494e43000000000050a3f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f60a4c545a00f0030000323032322e302e32")},
        {2023,Hex("5a42727573682046696c652e436f7079726967687420313937372d323032332e4d41584f4e20434f4d5055544552000000005088c57cf6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f6f60a4c545a00f00300000000000000000000")},
        {2027,Hex("5a42727573682046696c652e436f7079726967687420313937372d323032372e4d41584f4e20434f4d5055544552118e5256505e84030101a5f4a935cddbac939674452301000000000000004c545a00f10300003230323730313031")},
    };
    static readonly byte[] Magic={3,128,1,0}, End={3,136,0,0};
    static readonly byte[] Zeros=new byte[7], FF=Hex("ffffffffffffffff");
    const int Chunk=1024*1024;
    internal sealed class StageReport {
        public int source {get;set;} public int target {get;set;}
        public int mesh_groups {get;set;} public int record_count {get;set;}
        public long ignored_opaque_start_markers {get;set;} public long ignored_opaque_end_markers {get;set;}
        public int unchanged_type6 {get;set;} public int unchanged_type5 {get;set;} public int unchanged_type12 {get;set;}
        public Dictionary<string,int> changes {get;set;}
        public Dictionary<string,object> structural_details {get;set;}
    }
    internal sealed class Report {
        public bool forced {get;set;}
        public List<string> recovery_omissions {get;set;}
        public int source {get;set;} public int target {get;set;}
        public int requested_target {get;set;} public bool experimental {get;set;} public bool compatibility_bridge {get;set;}
        public string source_sha256 {get;set;} public string output_sha256 {get;set;}
        public string verification {get;set;} public bool runtime_verified {get;set;}
        public List<StageReport> stages {get;set;}
    }
    sealed class Node {
        public long Pos, Size; public int Type; public Node Parent;
        public List<Node> Children=new List<Node>();
        public long EndPos {get{return Pos+Size;}}
        public long Start {get{return Pos+10;}}
        public long Limit {get{return EndPos-4;}}
    }
    sealed class Tree {
        public int Version; public long IgnoredStart,IgnoredEnd; public List<Node> Roots=new List<Node>(), Flat=new List<Node>();
    }
    sealed class Edit {
        public long Pos,Length; public byte[] Data;
        public Edit(long p,long l,byte[] b){Pos=p;Length=l;Data=b;}
    }
    struct Gap {public long Pos,Length;public Gap(long p,long l){Pos=p;Length=l;}}
    static void Need(bool b,string s){if(!b)throw new InvalidDataException(s);}
    static byte[] Hex(string s){byte[] b=new byte[s.Length/2];for(int i=0;i<b.Length;i++)b[i]=Convert.ToByte(s.Substring(i*2,2),16);return b;}
    static FileStream Open(string p){return new FileStream(p,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.RandomAccess);}
    static int ReadFull(Stream s,byte[] b,int offset,int count){int n=0;while(n<count){int k=s.Read(b,offset+n,count-n);if(k==0)break;n+=k;}return n;}
    static byte[] ReadAt(Stream s,long p,int n){Need(p>=0&&n>=0&&p<=s.Length-n,"Unexpected end of file.");var b=new byte[n];s.Position=p;Need(ReadFull(s,b,0,n)==n,"Truncated file.");return b;}
    static bool Same(byte[] b,int at,byte[] x){if(at<0||at>b.Length-x.Length)return false;for(int i=0;i<x.Length;i++)if(b[at+i]!=x[i])return false;return true;}
    // Two independent 2027.0.1 saves have identical file signature and
    // format/build fields, but differ at two bounded header metadata slots.
    // Match all remaining bytes exactly; the parser and all 2027 record
    // validation still gate conversion. No other version profile is relaxed.
    static bool Header2027(byte[] h){
        var expected=Headers[2027];if(h.Length!=expected.Length)return false;
        for(int i=0;i<h.Length;i++){
            if((i>=46&&i<50)||(i>=56&&i<66))continue;
            if(h[i]!=expected[i])return false;
        }
        return true;
    }
    static int Version(Stream s){
        if(s.Length<92)return 0;var h=ReadAt(s,0,92);
        foreach(var item in Headers)if(Same(h,0,item.Value))return item.Key;
        return Header2027(h)?2027:ProbeHeader(h);
    }
    internal static int Detect(string path){using(var s=Open(path))return Version(s);}
    internal static int ActualTarget(int target){return target>=2024&&target<=2026?2023:target;}
    internal static bool CanConvert(int source,int requested){
        if(requested<2020||requested>2026||requested>=source)return false;
        return source==2027||(source>=2021&&source<=2023)||(MidYear(source)&&requested==2020);
    }
    static int NextVersion(int source){return source==2027?2023:MidYear(source)?2020:source-1;}
    static void Cancel(Func<bool> stop){if(stop!=null&&stop())throw new OperationCanceledException();}
    // Types 1,2,6,12 have no nested records in all reference files.
    // Only ignore marker lookalikes inside their validated payload limits;
    // never ignore an unexplained marker in a container or at a boundary.
    static bool OpaqueLeaf(int type){return type==1||type==2||type==6||type==12;}
    static InvalidDataException Detailed(string message,Dictionary<string,object> d){
        var e=new InvalidDataException(message);e.Data["ZTL_DIAGNOSTIC"]=d;return e;
    }
    static Dictionary<string,object> StageDiag(int year,string kind){
        return new Dictionary<string,object>{{"diagnostic_schema",5},{"stage_source",year},{"stage_target",NextVersion(year)},{"kind",kind}};
    }
    static void MarkerIssue(List<Dictionary<string,object>> issues,long p,string reason,Node parent,int? type,long? size){
        if(issues.Count>=32)return;
        issues.Add(new Dictionary<string,object>{{"offset",p},{"reason",reason},{"parent_type",parent==null?(int?)null:parent.Type},
            {"parent_offset",parent==null?(long?)null:parent.Pos},{"parent_size",parent==null?(long?)null:parent.Size},{"candidate_type",type},{"candidate_size",size}});
    }
    static InvalidDataException MarkerFailure(Tree t,Stream s,string message,long rawStart,long rawEnd,long ignoredStart,long ignoredEnd,long matchedEnd,long errors,List<Dictionary<string,object>> issues){
        var d=StageDiag(t.Version,"record_markers");
        d["source_bytes"]=s.Length;d["parsed_records"]=t.Flat.Count;d["raw_start_markers"]=rawStart;d["raw_end_markers"]=rawEnd;
        d["ignored_opaque_start_markers"]=ignoredStart;d["ignored_opaque_end_markers"]=ignoredEnd;d["matched_end_markers"]=matchedEnd;
        d["unexplained_markers"]=errors;d["marker_issues"]=issues;d["root_types"]=t.Roots.Take(32).Select(n=>n.Type).ToArray();
        return Detailed(message,d);
    }
    static Tree Parse(string path,Stream random,Func<bool> stop){
        var t=new Tree{Version=Version(random)};
        Need(t.Version!=0,"Unknown ZTL header/profile. Expected a recognized ZBrush 2020–2027 ZTL header.");
        var stack=new Stack<Node>();long rawStart=0,rawEnd=0,ignoredStart=0,ignoredEnd=0,matchedEnd=0,errors=0,pos=0;int carry=0;
        var issues=new List<Dictionary<string,object>>();
        byte[] buf=new byte[Chunk+3];
        using(var scan=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,Chunk,FileOptions.SequentialScan)){
            while(true){
                Cancel(stop);int got=ReadFull(scan,buf,carry,Chunk);int total=carry+got;
                for(int i=0;i<=total-4;i++){
                    if(buf[i]!=3)continue;
                    bool end=buf[i+1]==136&&buf[i+2]==0&&buf[i+3]==0;
                    bool start=buf[i+1]==128&&buf[i+2]==1&&buf[i+3]==0;
                    if(!end&&!start)continue;
                    long p=pos+i;if(end)rawEnd++;else rawStart++;
                    while(stack.Count>0&&p>=stack.Peek().EndPos)stack.Pop();
                    var parent=stack.Count==0?null:stack.Peek();
                    if(parent!=null&&OpaqueLeaf(parent.Type)&&p>=parent.Start&&p+4<=parent.Limit){
                        if(start)ignoredStart++;else ignoredEnd++;
                        continue;
                    }
                    if(end){
                        if(parent!=null&&p==parent.Limit)matchedEnd++;
                        else{errors++;MarkerIssue(issues,p,"end_not_at_record_boundary",parent,null,null);}
                        continue;
                    }
                    if(p>random.Length-10){errors++;MarkerIssue(issues,p,"truncated_header",parent,null,null);continue;}
                    var h=ReadAt(random,p+4,6);int type=h[0]|h[1]<<8;
                    long len=(uint)(h[2]|h[3]<<8|h[4]<<16|h[5]<<24);
                    if(len<14||len>random.Length-p||!Same(ReadAt(random,p+len-4,4),0,End)){
                        errors++;MarkerIssue(issues,p,"invalid_size_or_end",parent,type,len);continue;
                    }
                    if(parent!=null&&(p<parent.Start||p+len>parent.Limit)){
                        errors++;MarkerIssue(issues,p,"crossing_record_boundary",parent,type,len);
                        throw MarkerFailure(t,random,"Crossing ZTL records.",rawStart,rawEnd,ignoredStart,ignoredEnd,matchedEnd,errors,issues);
                    }
                    var node=new Node{Pos=p,Size=len,Type=type,Parent=parent};
                    if(parent!=null)parent.Children.Add(node);else t.Roots.Add(node);
                    t.Flat.Add(node);stack.Push(node);
                    Need(stack.Count<=256&&t.Flat.Count<=2000000,"ZTL structure exceeds research engine limits.");
                }
                if(got<Chunk)break;
                carry=Math.Min(3,total);Buffer.BlockCopy(buf,total-carry,buf,0,carry);pos+=total-carry;
            }
        }
        if(errors!=0||rawStart-ignoredStart!=t.Flat.Count||rawEnd-ignoredEnd!=matchedEnd||matchedEnd!=t.Flat.Count)
            throw MarkerFailure(t,random,"Unexpected record markers; unsupported layout.",rawStart,rawEnd,ignoredStart,ignoredEnd,matchedEnd,errors,issues);
        if(!t.Roots.Select(n=>n.Type).SequenceEqual(new[]{12,1,10,1004})||t.Roots[0].Pos!=92||t.Roots[3].EndPos!=random.Length)
            throw MarkerFailure(t,random,"Unsupported ZTL root layout.",rawStart,rawEnd,ignoredStart,ignoredEnd,matchedEnd,errors,issues);
        for(int i=1;i<t.Roots.Count;i++)Need(t.Roots[i-1].EndPos==t.Roots[i].Pos,"Unexpected root gaps.");
        t.IgnoredStart=ignoredStart;t.IgnoredEnd=ignoredEnd;
        return t;
    }
    static List<Gap> Gaps(Node n){
        var g=new List<Gap>();long p=n.Start;foreach(var c in n.Children){g.Add(new Gap(p,c.Pos-p));p=c.EndPos;}g.Add(new Gap(p,n.Limit-p));return g;
    }
    static bool At(Stream s,Gap g,int off,byte[] expected){return off>=0&&off+expected.Length<=g.Length&&Same(ReadAt(s,g.Pos+off,expected.Length),0,expected);}
    static void Del(List<Edit> edits,long p,long len){edits.Add(new Edit(p,len,new byte[0]));}
    static readonly byte[] Legacy2021Ext24=Hex("00000000000000000100000000000000000080bf01000000"), Legacy2021Ext4=Hex("0ad7a33c"), Legacy2021Ext24FlagZero=Hex("00000000000000000000000000000000000080bf01000000");
    static string BytesHex(byte[] b){return BitConverter.ToString(b).Replace("-","").ToLowerInvariant();}
    static string SliceHex(Stream s,Gap g,int off,int count){return off>=0&&off+count<=g.Length?BytesHex(ReadAt(s,g.Pos+off,count)):"unavailable";}
    // Observed extended mesh topologies and gap dimensions from supplied
    // diagnostics. The child records have their own validated boundaries.
    // Subdivided/nested payload child counts may vary without changing the
    // outer layout or mesh metadata slot offsets.
    static readonly HashSet<string> ExtendedMeshPatterns=new HashSet<string>{
        "2,13,4,13,4,13,3,14|1,0,1,0,13,0,26,13",
        "2,13,4,13,4,13,4|1,0,1,0,19,0,29",
        "2,13,4,13,4,13,3|1,0,1,0,13,0,35",
        "2,13,4,13,4,13,4,13,3|1,0,1,0,4,0,9,0,35",
        "2,13,4,13,4,13,4,13,3,14|1,0,1,0,4,0,9,0,26,13",
        "2,13,4,13,4,13,4|1,0,1,0,4,0,44",
        "2,13,4,13,4,13,4,7|1,0,1,0,4,0,32,12",
        "2,13,4,13,4,13,4,13,4|1,0,1,0,2,0,1,0,45",
        "2,13,4,13,4,13,4,14|1,0,1,0,4,0,35,13",
        "2,13,4,13,4,7|1,0,1,0,36,12",
        "2,13,4,13,4,13,4,13,1,88,19,14,7|1,0,1,0,4,0,17,0,0,0,18,1,12",
        "2,13,4,13,4,13,4,12,1,10|1,0,1,0,4,0,28,0,0,16",
        "2,13,4,13,4,14|1,0,1,0,39,13",
        "2,13,4,13,4,13,4,13,4,14,7|1,0,1,0,2,0,1,0,36,1,12",
        "2,13,4,13,4,13,4,13,1,88,19|1,0,1,0,4,0,17,0,0,0,27",
        "2,13,4,13,4,13,1,88,19|1,0,1,0,21,0,0,0,27",
        "2,13,4,13,4,14,7|1,0,1,0,39,1,12",
    };
    static int CanonicalMeshChildType(Node n){return n.Type==84?88:n.Type;}
    static bool ObservedExtendedMesh(Node n,List<Gap> g,int prefix){
        if(g.Count<2||g[0].Length!=prefix||n.Children.Count>65)return false;
        string sig=string.Join(",",n.Children.Select(CanonicalMeshChildType))+"|"+string.Join(",",g.Skip(1).Select(x=>x.Length));
        if(!ExtendedMeshPatterns.Contains(sig))return false;
        foreach(var c in n.Children){
            // Only relax descendants of the known optional container records.
            // The leaf records and the required data pair retain their checks.
            if(new[]{1,2,7,12,13}.Contains(c.Type)&&c.Children.Count!=0)return false;
            if(c.Type==4&&c.Children.Count!=1)return false;
            if(new[]{3,10,14,84,88}.Contains(c.Type)&&c.Children.Count==0)return false;
        }
        return true;
    }
    static bool MeshChildren(Node n,int year){
        if(year==2027)return n.Children.Select(c=>c.Type).SequenceEqual(new[]{2,13,4,13,4});
        if(ObservedExtendedMesh(n,Gaps(n),year==2023?420:412))return true;
        if(n.Children.Count<1||n.Children.Count>65||(n.Children.Count%2)!=1||n.Children[0].Type!=2||n.Children[0].Children.Count!=0)return false;
        for(int i=1;i<n.Children.Count;i+=2)
            if(n.Children[i].Type!=13||n.Children[i].Children.Count!=0||n.Children[i+1].Type!=4)return false;
        return true;
    }
    static bool MeshGaps(List<Gap> g,int prefix,int tail){
        if(g.Count<2||g[0].Length!=prefix||g[g.Count-1].Length!=tail)return false;
        for(int i=1;i<g.Count-1;i++)if(g[i].Length!=(i%2==1?1:0))return false;
        return true;
    }
    static void CheckMeshChildren(Stream s,Tree t,List<Node> mesh,int year,Func<bool> stop){
        if(mesh.Count>0&&mesh.All(n=>MeshChildren(n,year)))return;
        var d=StageDiag(year,"mesh_child_layout");d["source_bytes"]=s.Length;d["record_count"]=t.Flat.Count;d["mesh_count"]=mesh.Count;
        d["record_type_counts"]=t.Flat.GroupBy(n=>n.Type).ToDictionary(g=>g.Key.ToString(),g=>g.Count());
        var groups=new Dictionary<string,Dictionary<string,object>>();int ordinal=0,bad=0,omitted=0;
        foreach(var n in mesh){
            Cancel(stop);ordinal++;bool supported=MeshChildren(n,year);if(!supported)bad++;
            var g=Gaps(n);var child=n.Children.Take(128).Select(c=>c.Type).ToArray();
            var sizes=g.Take(129).Select(x=>x.Length).ToArray();
            string key=n.Children.Count+"|"+string.Join(",",child)+"|"+string.Join(",",n.Children.Take(128).Select(c=>c.Children.Count))+"|"+string.Join(",",sizes)+"|"+supported;
            Dictionary<string,object> e;
            if(groups.TryGetValue(key,out e)){e["count"]=(int)e["count"]+1;continue;}
            if(groups.Count>=64){omitted++;continue;}
            e=new Dictionary<string,object>{{"mesh_ordinal",ordinal},{"record_offset",n.Pos},{"count",1},{"child_count",n.Children.Count},{"child_types",child},
                {"child_record_sizes",n.Children.Take(128).Select(c=>c.Size).ToArray()},{"child_child_counts",n.Children.Take(128).Select(c=>c.Children.Count).ToArray()},
                {"gap_lengths",sizes},{"supported",supported},{"prefix_extension_364_8",SliceHex(s,g[0],364,8)},
                {"prefix_extension_128_24",SliceHex(s,g[0],128,24)},{"prefix_extension_260_4",SliceHex(s,g[0],260,4)},{"tail_0_7",SliceHex(s,g[g.Count-1],0,7)}};
            groups.Add(key,e);
        }
        d["mismatched_meshes"]=bad;d["mesh_layout_groups"]=groups.Values.ToArray();d["omitted_meshes"]=omitted;
        throw Detailed("Unsupported mesh child layout. Detailed layout report saved when compatibility report is enabled.",d);
    }
    static bool Known2021Mesh(Stream s,Node n,List<Gap> g){
        var tail=g[g.Count-1];
        return g[0].Length==412&&(tail.Length==48||ObservedExtendedMesh(n,g,412))&&(At(s,g[0],128,Legacy2021Ext24)||At(s,g[0],128,Legacy2021Ext24FlagZero))&&At(s,g[0],260,Legacy2021Ext4)&&At(s,tail,0,Zeros);
    }
    // Only structural metadata: never includes vertex/texture data, file paths or SubTool names.
    static void Check2021Meshes(Stream s,Tree t,List<Node> mesh,Func<bool> stop){
        int mismatched=0,ordinal=0,omitted=0;
        var groups=new Dictionary<string,Dictionary<string,object>>();
        Dictionary<string,object> first=null;
        foreach(var n in mesh){
            Cancel(stop);ordinal++;var g=Gaps(n);var tail=g[g.Count-1];
            if(Known2021Mesh(s,n,g))continue;
            mismatched++;
            string a=SliceHex(s,g[0],128,24),b=SliceHex(s,g[0],260,4),c=SliceHex(s,tail,0,7);
            string key=string.Join(",",g.Select(x=>x.Length.ToString()).ToArray())+"|"+a+"|"+b+"|"+c;
            Dictionary<string,object> entry;
            if(groups.TryGetValue(key,out entry)){entry["count"]=(int)entry["count"]+1;continue;}
            entry=new Dictionary<string,object>{
                {"first_mesh_ordinal",ordinal},{"first_record_offset",n.Pos},{"count",1},
                {"gap_lengths",g.Select(x=>x.Length).ToArray()},{"child_types",n.Children.Select(x=>x.Type).ToArray()},{"child_child_counts",n.Children.Select(x=>x.Children.Count).ToArray()},{"extension_128_24",a},{"extension_260_4",b},{"tail_0_7",c},
                {"extension_128_matches",a==BytesHex(Legacy2021Ext24)||a==BytesHex(Legacy2021Ext24FlagZero)},{"extension_260_matches",b==BytesHex(Legacy2021Ext4)},{"tail_matches",c==BytesHex(Zeros)}
            };
            if(first==null)first=entry;
            if(groups.Count<100)groups.Add(key,entry);else omitted++;
        }
        if(mismatched==0)return;
        var diag=new Dictionary<string,object>{
            {"diagnostic_schema",1},{"stage_source",2021},{"stage_target",2020},{"source_bytes",s.Length},
            {"record_count",t.Flat.Count},{"mesh_count",mesh.Count},{"mismatched_meshes",mismatched},
            {"expected_prefix_bytes",412},{"expected_tail_bytes",48},{"expected_extension_128_24",BytesHex(Legacy2021Ext24)},
            {"accepted_extension_128_24_flag_zero",BytesHex(Legacy2021Ext24FlagZero)},{"expected_extension_260_4",BytesHex(Legacy2021Ext4)},{"expected_tail_0_7",BytesHex(Zeros)},
            {"mismatch_groups",groups.Values.ToArray()},{"omitted_meshes",omitted}
        };
        var error=new InvalidDataException("2021 mesh metadata differs from researched profile. Mesh "+first["first_mesh_ordinal"]+" at offset "+first["first_record_offset"]+"; "+mismatched+"/"+mesh.Count+" mesh(es) differ. ext24="+first["extension_128_24"]+", ext4="+first["extension_260_4"]+", tail7="+first["tail_0_7"]+". No output was written. Send ZTL_DIAGNOSTIC JSON for research.");
        error.Data["ZTL_DIAGNOSTIC"]=diag;throw error;
    }
    // Compare matched 2021/2023 Santa mesh ordinals: the variable bytes
    // at 2023 +372..373 match 2021 +364..365 in all five reported cases.
    // The older zero-valued reference fixtures allowed an ambiguous +366
    // deletion. Use aligned +364; preserve the following legacy float bytes.
    const int Mesh2023ExtensionOffset=364;
    static readonly byte[] Legacy2023Ext8=Hex("0000000001000000");
    static bool Known2023Mesh(Stream s,Node n,List<Gap> g){
        return (MeshGaps(g,420,48)||ObservedExtendedMesh(n,g,420))&&At(s,g[0],Mesh2023ExtensionOffset,Legacy2023Ext8);
    }
    // Report bounded metadata signatures, including both matching and unknown
    // variants. Never relax the conversion whitelist on the basis of a guess.
    static void Check2023Meshes(Stream s,Tree t,List<Node> mesh,Func<bool> stop){
        int mismatched=0,ordinal=0,omitted=0;
        var groups=new Dictionary<string,Dictionary<string,object>>();
        Dictionary<string,object> first=null;
        foreach(var n in mesh){
            Cancel(stop);ordinal++;var g=Gaps(n);var tail=g[g.Count-1];
            bool known=Known2023Mesh(s,n,g);
            if(!known)mismatched++;
            string ext=SliceHex(s,g[0],Mesh2023ExtensionOffset,8);
            string following=SliceHex(s,g[0],372,4);
            string a=SliceHex(s,g[0],128,24),b=SliceHex(s,g[0],260,4),c=SliceHex(s,tail,0,7);
            string key=string.Join(",",g.Select(x=>x.Length.ToString()).ToArray())+"|"+ext+"|"+following+"|"+a+"|"+b+"|"+c;
            Dictionary<string,object> entry;
            if(groups.TryGetValue(key,out entry)){entry["count"]=(int)entry["count"]+1;continue;}
            entry=new Dictionary<string,object>{
                {"first_mesh_ordinal",ordinal},{"first_record_offset",n.Pos},{"count",1},
                {"gap_lengths",g.Select(x=>x.Length).ToArray()},{"child_types",n.Children.Select(x=>x.Type).ToArray()},{"child_child_counts",n.Children.Select(x=>x.Children.Count).ToArray()},
                {"extension_364_8",ext},{"extension_364_matches",ext==BytesHex(Legacy2023Ext8)},
                {"legacy_372_4",following},{"prior_rule_366_8",SliceHex(s,g[0],366,8)},
                {"extension_128_24",a},{"extension_260_4",b},{"tail_0_7",c},
                {"matches_known_2023_profile",known}
            };
            if(!known&&first==null)first=entry;
            if(groups.Count<100)groups.Add(key,entry);else omitted++;
        }
        if(mismatched==0)return;
        var diag=new Dictionary<string,object>{
            {"diagnostic_schema",3},{"stage_source",2023},{"stage_target",2022},{"source_bytes",s.Length},
            {"record_count",t.Flat.Count},{"mesh_count",mesh.Count},{"mismatched_meshes",mismatched},
            {"expected_prefix_bytes",420},{"expected_tail_bytes",48},
            {"expected_extension_364_8",BytesHex(Legacy2023Ext8)},
            {"first_mismatch",first},{"mesh_metadata_groups",groups.Values.ToArray()},{"omitted_meshes",omitted}
        };
        var error=new InvalidDataException("2023 mesh metadata differs from researched profile. Mesh "+first["first_mesh_ordinal"]+" at offset "+first["first_record_offset"]+"; "+mismatched+"/"+mesh.Count+" mesh(es) differ. ext8="+first["extension_364_8"]+". No output was written. Send ZTL_DIAGNOSTIC JSON for research.");
        error.Data["ZTL_DIAGNOSTIC"]=diag;throw error;
    }
    static void Count(Dictionary<string,int> dict,string k){int n;dict.TryGetValue(k,out n);dict[k]=n+1;}
    static int CountOf(Dictionary<string,int> d,string key){int n;return d.TryGetValue(key,out n)?n:0;}
    // The 2022 root tool table contains descriptor entries (flags, color,
    // NUL-terminated name, five old bytes, eight FF extension bytes, optional
    // separator). Match the position structurally, not by searching arbitrary FF
    // runs. Preserve any nonzero legacy flags immediately before/after the slot.
    static bool TryRootSlots(Stream s,Node n,List<Gap> g,List<Edit> planned,Func<bool> stop,out string failure,out int extendedSlots){
        failure=null;extendedSlots=0;
        if(n.Children.Count<4||(n.Children.Count-4)%3!=0||!n.Children.Take(4).Select(c=>c.Type).SequenceEqual(new[]{13,1,84,19})){
            failure="root child hierarchy differs";return false;
        }
        for(int i=4;i<n.Children.Count;i+=3)
            if(n.Children[i].Type!=12||n.Children[i+1].Type!=10||n.Children[i+2].Type!=13){failure="root subtool triplets differ";return false;}
        for(int i=1;i<g.Count;i++){
            Cancel(stop);
            if(i<4||(i-4)%3!=0){if(g[i].Length!=0){failure="nonempty gap outside descriptor table";return false;}continue;}
            if(g[i].Length>16*1024*1024){failure="oversized descriptor table";return false;}
            var b=ReadAt(s,g[i].Pos,(int)g[i].Length);int p=0;
            if(i==4){
                if(b.Length<8||!Same(b,0,new byte[4])||(!Same(b,4,new byte[4])&&!Same(b,4,Hex("0b000000")))){failure="unrecognized table prefix";return false;}
                p=8;
            }
            while(p<b.Length){
                if(b.Length-p<22||b[p+7]!=0){failure="descriptor header differs at gap "+i+", offset "+p;return false;}
                int nameEnd=Array.IndexOf(b,(byte)0,p+8);
                if(nameEnd<0||nameEnd-(p+8)>4096){failure="descriptor name boundary differs at gap "+i;return false;}
                int slot=nameEnd+6;
                if(!Same(b,slot,FF)){
                    // Reported variant: normal expected slot is five bytes early.
                    // The observed 8-byte FF ends immediately before the exact
                    // 5-byte table separator; keep all intervening legacy bytes.
                    // The metadata after a normal name may instead contain a
                    // second nonempty NUL-terminated string and a 32-bit
                    // legacy value (the supplied Folder screenshot suggests
                    // name/count, but the exact semantics are not assumed).
                    // Parse the second string by its delimiter, not a fixed
                    // 4/5-byte shift, and retain the entire string and word.
                    int secondStart=nameEnd+1;
                    int secondEnd=secondStart<b.Length?Array.IndexOf(b,(byte)0,secondStart):-1;
                    int shifted=secondEnd+5;
                    int expectedDescriptors=1+(n.Children.Count-4)/3;
                    bool bounded=secondEnd>secondStart&&secondEnd-secondStart<=4096&&shifted>=5&&shifted+8<=b.Length;
                    bool validText=bounded;
                    if(validText)for(int j=secondStart;j<secondEnd;j++)if(b[j]<32||b[j]==127){validText=false;break;}
                    uint legacy=bounded?(uint)(b[shifted-4]|b[shifted-3]<<8|b[shifted-2]<<16|b[shifted-1]<<24):0;
                    bool legacyStorm=i>=7&&p>0&&shifted-slot==5&&legacy==43&&shifted+13==b.Length;
                    bool boundary=bounded&&(shifted+8==b.Length?i==g.Count-1:Same(b,shifted+8,Hex("000b000000")));
                    if(i>=7&&validText&&boundary&&((legacy>0&&legacy<=(uint)expectedDescriptors)||legacyStorm)&&Same(b,shifted,FF)){
                        slot=shifted;extendedSlots++;
                    }else{failure="extension is not at descriptor boundary at gap "+i+", offset "+slot;return false;}
                }
                planned.Add(new Edit(g[i].Pos+slot,8,new byte[0]));
                p=slot+8;
                if(p==b.Length){
                    if(i!=g.Count-1){failure="descriptor separator missing at gap "+i;return false;}
                    break;
                }
                if(!Same(b,p+1,Hex("0b000000"))){failure="descriptor separator differs at gap "+i+", offset "+p;return false;}
                p+=5;
            }
        }
        int expected=1+(n.Children.Count-4)/3;
        if(planned.Count!=expected){failure="descriptor count "+planned.Count+" differs from expected "+expected;return false;}
        return true;
    }
    static InvalidDataException ToolGapFailure(Stream s,Node n,Node root,List<Gap> g,int index,int marker,string reason,string grammar,Dictionary<string,int> changes){
        var d=StageDiag(2022,"tool_extension_context");
        d["container_offset"]=n.Pos;d["is_root_container"]=n==root;d["child_count"]=n.Children.Count;d["child_types"]=n.Children.Take(128).Select(c=>c.Type).ToArray();
        d["gap_lengths"]=g.Take(2048).Select(x=>x.Length).ToArray();d["structural_parser_reason"]=grammar;d["gap_index"]=index;d["marker_offset_in_gap"]=marker;d["planned_changes"]=new Dictionary<string,int>(changes);
        var samples=new List<Dictionary<string,object>>();
        for(int i=1;i<g.Count&&samples.Count<512;i++){
            if(g[i].Length>16*1024*1024)continue;
            var b=ReadAt(s,g[i].Pos,(int)g[i].Length);
            for(int j=0;j<=b.Length-8&&samples.Count<512;j++)if(Same(b,j,FF)){
                samples.Add(new Dictionary<string,object>{{"gap_index",i},{"gap_length",g[i].Length},{"marker_offset",j},
                    {"before_6",j>=6?BytesHex(b.Skip(j-6).Take(6).ToArray()):"unavailable"},
                    {"after_5",BytesHex(b.Skip(j+8).Take(5).ToArray())},{"at_gap_end",j+8==b.Length}});j+=7;
            }
        }
        d["extension_candidates"]=samples;return Detailed(reason,d);
    }
    static bool IsDescendantOf(Node n,HashSet<Node> ancestors){
        for(var p=n.Parent;p!=null;p=p.Parent)if(ancestors.Contains(p))return true;
        return false;
    }
    static bool PrimaryContainerShape(Node n,int toolType,int meshType,bool root){
        if(n.Type!=toolType||n.Children.Count<3)return false;
        if(!n.Children.Take(3).Select(c=>c.Type).SequenceEqual(new[]{13,1,meshType}))return false;
        if(Gaps(n)[0].Length!=25||n.Children[0].Children.Count!=0||n.Children[1].Children.Count!=0)return false;
        if(root){
            if(n.Children.Count<4||n.Children[3].Type!=19||(n.Children.Count-4)%3!=0)return false;
            for(int i=4;i<n.Children.Count;i+=3)
                if(n.Children[i].Type!=12||n.Children[i+1].Type!=10||n.Children[i+2].Type!=toolType)return false;
        }else if(n.Children.Count!=3&&(n.Children.Count!=4||n.Children[3].Type!=19))return false;
        return true;
    }
    static bool Auxiliary13(Node n){
        // A non-tool data container observed in W_Staff048: paired 13/4
        // records rather than the [13,1,mesh,(19)] tool header. Its content
        // and type must not be rewritten as if it were a SubTool.
        if(n.Type!=13||n.Children.Count<2||n.Children.Count%2!=0)return false;
        for(int i=0;i<n.Children.Count;i+=2)
            if(n.Children[i].Type!=13||n.Children[i].Children.Count!=0||n.Children[i+1].Type!=4)return false;
        return true;
    }
    static HashSet<Node> IdentifyToolContainers(Tree t,Node root,List<Node> mesh,int year,out List<Node> auxiliary,out int embedded){
        int toolType=year==2021?11:13,meshType=year==2023?88:84;
        var all=t.Flat.Where(n=>n.Type==toolType&&n.Children.Count>0).ToList();
        var tools=new HashSet<Node>();var primary=new HashSet<Node>();auxiliary=new List<Node>();embedded=0;
        bool valid=PrimaryContainerShape(root,toolType,meshType,true);
        if(valid){
            tools.Add(root);primary.Add(root.Children[2]);
            for(int i=6;i<root.Children.Count;i+=3){
                var child=root.Children[i];if(!PrimaryContainerShape(child,toolType,meshType,false)){valid=false;break;}
                tools.Add(child);primary.Add(child.Children[2]);
            }
        }
        if(valid){
            foreach(var m in mesh)if(!primary.Contains(m)){
                if(!IsDescendantOf(m,primary)){valid=false;break;}
                embedded++;
            }
        }
        if(valid){
            foreach(var n in all)if(!tools.Contains(n)){
                if(toolType==13&&Auxiliary13(n)&&IsDescendantOf(n,primary))auxiliary.Add(n);
                else{valid=false;break;}
            }
        }
        if(valid&&tools.Count+embedded==mesh.Count&&tools.Count>0)return tools;
        var d=StageDiag(year,"tool_container_layout");d["mesh_count"]=mesh.Count;d["candidate_container_count"]=all.Count;
        d["recognized_tool_count"]=tools.Count;d["recognized_embedded_mesh_count"]=embedded;
        d["root_container_type"]=root.Type;d["root_child_types"]=root.Children.Take(128).Select(c=>c.Type).ToArray();
        d["unassigned_mesh_examples"]=mesh.Where(m=>!primary.Contains(m)&&!IsDescendantOf(m,primary)).Take(24).Select(n=>new {offset=n.Pos,parent_type=n.Parent==null?-1:n.Parent.Type,child_types=n.Children.Take(32).Select(c=>c.Type).ToArray()}).ToArray();
        d["other_container_examples"]=all.Where(n=>!tools.Contains(n)).Take(32).Select(n=>new {offset=n.Pos,parent_type=n.Parent==null?-1:n.Parent.Type,child_types=n.Children.Take(32).Select(c=>c.Type).ToArray(),gap_lengths=Gaps(n).Take(33).Select(g=>g.Length).ToArray()}).ToArray();
        throw Detailed("Unsupported tool container hierarchy.",d);
    }
    // Profiles observed in actual structural reports. The eight-pair layout
    // appears identically in Dullahan and Hyperloop. Preserve the fifth prefix
    // byte and every child/gap; only remove the four zero extension bytes.
    static int Type19Profile(Stream s,Node n,List<Gap> g){
        if(g[0].Length==18&&At(s,g[0],0,new byte[4]))return 1;
        if(g.Select(x=>x.Length).SequenceEqual(new long[]{5,0,1,0,2,0,1,0,9,0,4,0,172})
            &&n.Children.Select(c=>c.Type).SequenceEqual(new[]{13,4,13,4,13,4,13,4,13,4,13,4})
            &&At(s,g[0],0,Hex("0000000001")))return 2;
        if(g.Select(x=>x.Length).SequenceEqual(new long[]{5,0,1,0,1,0,1,0,1,0,9,0,3,0,1,0,172})
            &&n.Children.Select(c=>c.Type).SequenceEqual(new[]{13,4,13,4,13,4,13,4,13,4,13,4,13,4,13,4})
            &&n.Children.Where((c,i)=>i%2==0).All(c=>c.Children.Count==0)
            &&At(s,g[0],0,new byte[4]))return 3;
        return 0;
    }
    static Dictionary<string,object> RecordLayout(Stream s,Node n){
        var g=Gaps(n);
        return new Dictionary<string,object>{{"record_offset",n.Pos},{"record_size",n.Size},{"record_type",n.Type},
            {"parent_type",n.Parent==null?-1:n.Parent.Type},{"parent_offset",n.Parent==null?-1:n.Parent.Pos},
            {"child_count",n.Children.Count},{"child_types",n.Children.Take(128).Select(c=>c.Type).ToArray()},
            {"child_record_sizes",n.Children.Take(128).Select(c=>c.Size).ToArray()},
            {"child_child_counts",n.Children.Take(128).Select(c=>c.Children.Count).ToArray()},
            {"gap_lengths",g.Take(129).Select(x=>x.Length).ToArray()},{"prefix_0_4",SliceHex(s,g[0],0,4)},
            {"prefix_0_5",SliceHex(s,g[0],0,5)}};
    }
    static void CheckType19Profiles(Stream s,Tree t,Func<bool> stop){
        var groups=new Dictionary<string,Dictionary<string,object>>();int bad=0,omitted=0;
        foreach(var n in t.Flat.Where(n=>n.Type==19)){
            Cancel(stop);var g=Gaps(n);
            if(Type19Profile(s,n,g)!=0)continue;
            bad++;var prefix=SliceHex(s,g[0],0,5);
            string key=n.Children.Count+"|"+string.Join(",",n.Children.Take(128).Select(c=>c.Type))+"|"+string.Join(",",g.Take(129).Select(x=>x.Length))+"|"+prefix;
            Dictionary<string,object> detail;
            if(groups.TryGetValue(key,out detail)){detail["count"]=(int)detail["count"]+1;continue;}
            if(groups.Count>=64){omitted++;continue;}
            detail=RecordLayout(s,n);detail["count"]=1;groups.Add(key,detail);
        }
        if(bad>0){
            var d=StageDiag(2021,"type19_layout");d["source_bytes"]=s.Length;
            d["mismatched_records"]=bad;d["type19_layout_groups"]=groups.Values.ToArray();d["omitted_records"]=omitted;
            throw Detailed("Unknown type-19 extension. All unsupported layouts collected.",d);
        }
    }
    static Dictionary<string,object> StructuralDetails(Stream s,Tree t,List<Node> mesh,int year,Func<bool> stop){
        var examples=new List<Dictionary<string,object>>();int count=0;
        var meshSet=new HashSet<Node>(mesh);
        var ordinal=mesh.Select((n,i)=>new {n,i}).ToDictionary(x=>x.n,x=>x.i+1);
        // Report nonstandard mesh and optional record ancestry even on success:
        // a valid serialized tree does not prove that ZBrush reads every SubTool.
        foreach(var n in t.Flat){
            Cancel(stop);
            bool extended=meshSet.Contains(n)&&year!=2027&&ObservedExtendedMesh(n,Gaps(n),year==2023?420:412);
            bool optional=n.Type==3||n.Type==7||n.Type==14||Auxiliary13(n);
            bool shortTexture=year==2021&&n.Type==19&&Type19Profile(s,n,Gaps(n))>=2;
            if(!extended&&!optional&&!shortTexture)continue;
            count++;if(examples.Count>=128)continue;
            var detail=RecordLayout(s,n);detail["category"]=extended?"extended_mesh":optional?"optional_or_auxiliary":"short_type19";
            var m=n;while(m!=null&&!meshSet.Contains(m))m=m.Parent;
            if(m!=null)detail["mesh_ordinal"]=ordinal[m];
            if(extended){var g=Gaps(n);detail["tail_0_7"]=SliceHex(s,g[g.Count-1],0,7);}
            if(shortTexture)detail["type19_profile"]=Type19Profile(s,n,Gaps(n));
            examples.Add(detail);
        }
        return new Dictionary<string,object>{{"complex_record_count",count},{"complex_record_examples",examples},{"omitted_examples",count-examples.Count}};
    }
    static long PlanNode(Stream s,Node n,int source,Node rootContainer,HashSet<Node> tools,List<Edit> edits,Dictionary<string,int> changes,Func<bool> stop){
        Cancel(stop);long removed=0;int type=n.Type;
        List<Gap> g=null;
        if(source==2027&&type==93){
            // Observed 2027 mesh wrapper: 36-byte UUID, NUL, 8 bytes of metadata,
            // the legacy 420-byte mesh prefix and a four-byte zero extension in the tail.
            g=Gaps(n);var tail=g[g.Count-1];
            Need(g.Count==6&&g[0].Length==465&&g[1].Length==1&&g[2].Length==0&&g[3].Length==1&&g[4].Length==0&&tail.Length==52,"Unexpected 2027 mesh layout.");
            Guid id;var uuid=System.Text.Encoding.ASCII.GetString(ReadAt(s,g[0].Pos,36));
            Need(Guid.TryParseExact(uuid,"D",out id)&&At(s,g[0],36,new byte[1])&&At(s,g[0],41,new byte[4]),"Unrecognized 2027 mesh metadata.");
            Need(At(s,g[0],45+Mesh2023ExtensionOffset,Legacy2023Ext8)&&At(s,tail,0,new byte[4]),"Unrecognized 2027 mesh extension.");
            Del(edits,g[0].Pos,45);Del(edits,tail.Pos,4);removed+=49;type=88;Count(changes,"93_to_88");Count(changes,"mesh_metadata_removed");
        }else if(source==2027&&type==15){
            // Observed tool wrapper: five extra leaf records and a four-byte flag.
            // Remove only the exact default sentinel payloads; never drop nondefault data.
            g=Gaps(n);Need(n.Children.Count>=9&&g[0].Length==25&&g[1].Length==0&&g[2].Length==0&&g[3].Length==0&&g[4].Length==7&&At(s,g[4],0,Hex("00000003000000")),"Unknown 2027 tool wrapper.");
            Need(n.Children.Take(9).Select(c=>c.Type).SequenceEqual(new[]{13,1,93,19,2,2,2,2,2}),"Unknown 2027 tool children.");
            Need(n==rootContainer?(n.Children.Count-9)%3==0:n.Children.Count==9&&g[9].Length==0,"Unknown 2027 tool hierarchy.");
            if(n==rootContainer)for(int i=9;i<n.Children.Count;i+=3)Need(n.Children[i].Type==12&&n.Children[i+1].Type==10&&n.Children[i+2].Type==15&&g[i+1].Length==0&&g[i+2].Length==0,"Unknown 2027 SubTool hierarchy.");
            Del(edits,g[4].Pos+3,4);removed+=4;Count(changes,"tool_flag_removed");
            for(int i=4;i<9;i++){
                var c=n.Children[i];
                Need(c.Children.Count==0&&c.Size==22&&Same(ReadAt(s,c.Start,8),0,Hex("ffffffff00000000")),"Nondefault 2027 tool metadata; refusing to discard it.");
                if(i<8)Need(g[i+1].Length==0,"Unexpected 2027 metadata gap.");
                Del(edits,c.Pos,c.Size);removed+=c.Size;Count(changes,"default_metadata_records_removed");
            }
            type=13;Count(changes,"15_to_13");
        }else if(source==2023&&type==88){
            g=Gaps(n);Need(Known2023Mesh(s,n,g),"Unknown 2023 mesh layout or extension.");
            if(n.Children.Count!=5)Count(changes,"2023_variable_mesh_pairs");
            if(ObservedExtendedMesh(n,g,420))Count(changes,"extended_mesh_profile_experimental");
            if(!At(s,g[0],Mesh2023ExtensionOffset+8,new byte[2]))Count(changes,"2023_nonzero_legacy_bytes_preserved");
            Del(edits,g[0].Pos+Mesh2023ExtensionOffset,8);removed+=8;type=84;Count(changes,"88_to_84");
        }else if(source==2022&&type==13&&tools.Contains(n)){
            g=Gaps(n);
            if(g[0].Length!=25)throw ToolGapFailure(s,n,rootContainer,g,0,-1,"Unexpected 2022 tool container prefix.",null,changes);
            type=11;Count(changes,"13_to_11");
            var structural=new List<Edit>();string grammar=null;int extendedSlots=0;
            if(n==rootContainer&&TryRootSlots(s,n,g,structural,stop,out grammar,out extendedSlots)){
                foreach(var e in structural){edits.Add(e);removed+=8;Count(changes,"root_extension_removed");Count(changes,"root_extension_structural");}
                if(extendedSlots>0)changes["extended_descriptor_profile_experimental"]=extendedSlots;
            }else{
                // Retain the previously supported exact-default path for older
                // fixtures whose table cannot be interpreted by the new grammar.
                for(int i=1;i<g.Count;i++){
                    Cancel(stop);
                    if(g[i].Length>16*1024*1024)throw ToolGapFailure(s,n,rootContainer,g,i,-1,"Unsupported oversized tool gap.",grammar,changes);
                    byte[] b=ReadAt(s,g[i].Pos,(int)g[i].Length);
                    for(int j=0;j<=b.Length-8;j++){
                        if(!Same(b,j,FF))continue;
                        if(n!=rootContainer)throw ToolGapFailure(s,n,rootContainer,g,i,j,"Unknown nested tool extension.",grammar,changes);
                        if(!(j>=6&&Same(b,j-6,new byte[6])&&(j+8==b.Length||b[j+8]==0)))
                            throw ToolGapFailure(s,n,rootContainer,g,i,j,"Unknown 2022 tool extension context.",grammar,changes);
                        Del(edits,g[i].Pos+j,8);removed+=8;Count(changes,"root_extension_removed");j+=7;
                    }
                }
            }
        }else if(source==2021&&type==84){
            g=Gaps(n);var tail=g[g.Count-1];
            Need(g[0].Length==412&&(tail.Length==48||ObservedExtendedMesh(n,g,412)),"Unexpected 2021 mesh layout.");
            if(ObservedExtendedMesh(n,g,412))Count(changes,"extended_mesh_profile_experimental");
            Need(Known2021Mesh(s,n,g),"Unknown 2021 mesh extension.");
            // Santa 2021 fixture shows the same layout as legacy examples, with
            // the observed 32-bit slot at prefix +136 set to 0 instead of 1.
            // Exact whitelisting: all other extension bytes must still match.
            if(At(s,g[0],128,Legacy2021Ext24FlagZero))Count(changes,"2021_mesh_flag_zero");
            Del(edits,g[0].Pos+128,24);Del(edits,g[0].Pos+260,4);Del(edits,tail.Pos,7);removed+=35;type=75;Count(changes,"84_to_75");
        }else if(source==2021&&type==19){
            g=Gaps(n);
            int profile=Type19Profile(s,n,g);
            if(profile==0)throw Detailed("Unknown type-19 extension.",RecordLayout(s,n));
            if(profile==2)Count(changes,"2021_short_type19_prefix");
            if(profile==3)Count(changes,"2021_eight_pair_type19_experimental");
            Del(edits,g[0].Pos,4);removed+=4;type=18;Count(changes,"19_to_18");
        }
        for(int i=0;i<n.Children.Count;i++){if(source==2027&&n.Type==15&&i>=4&&i<9)continue;removed+=PlanNode(s,n.Children[i],source,rootContainer,tools,edits,changes,stop);}
        if(removed>0||type!=n.Type){
            long size=n.Size-removed;Need(size>=14&&size<=uint.MaxValue,"Invalid rebuilt record size.");
            byte[] h={(byte)type,(byte)(type>>8),(byte)size,(byte)(size>>8),(byte)(size>>16),(byte)(size>>24)};
            edits.Add(new Edit(n.Pos+4,6,h));
        }
        return removed;
    }
    static void Copy(Stream from,Stream to,long count,byte[] buf,Func<bool> stop){
        Need(count>=0,"Overlapping edits.");while(count>0){Cancel(stop);int n=(int)Math.Min(count,buf.Length);Need(ReadFull(from,buf,0,n)==n,"Source truncated.");to.Write(buf,0,n);count-=n;}
    }
    static InvalidDataException ProtectedFailure(int year,int type,int ordinal,Node before,Node after,string reason,int editCount,long? relativeOffset=null){
        var d=StageDiag(year,"protected_record_verification");d["record_type"]=type;d["record_ordinal"]=ordinal;
        d["source_offset"]=before==null?(long?)null:before.Pos;d["source_size"]=before==null?(long?)null:before.Size;
        d["output_offset"]=after==null?(long?)null:after.Pos;d["output_size"]=after==null?(long?)null:after.Size;
        d["source_child_types"]=before==null?new int[0]:before.Children.Take(64).Select(n=>n.Type).ToArray();
        d["output_child_types"]=after==null?new int[0]:after.Children.Take(64).Select(n=>n.Type).ToArray();
        d["planned_edit_count"]=editCount;d["first_relative_offset"]=relativeOffset;d["reason"]=reason;
        return Detailed("Protected record verification failed: type "+type+", record "+ordinal+": "+reason,d);
    }
    static int FirstEditAtOrAfter(List<Edit> sorted,long pos){
        int lo=0,hi=sorted.Count;while(lo<hi){int mid=lo+(hi-lo)/2;if(sorted[mid].Pos<pos)lo=mid+1;else hi=mid;}return lo;
    }
    static long CompareExact(Stream a,Stream b,long count,byte[] p,byte[] q,Func<bool> stop){
        long at=0;
        while(at<count){
            Cancel(stop);int n=(int)Math.Min(count-at,p.Length);
            if(ReadFull(a,p,0,n)!=n||ReadFull(b,q,0,n)!=n)return at;
            for(int j=0;j<n;j++)if(p[j]!=q[j])return at+j;
            at+=n;
        }
        return -1;
    }
    // For protected leaf data require exact equality. A protected *container*
    // may contain a legitimate, separately validated version-specific child.
    // In that case allow only its planned length-header edit and edits wholly
    // inside immediate child boundaries; compare every other original byte,
    // and compare every replacement byte independently against the plan.
    static int VerifyProtected(Stream a,Tree ta,Stream b,Tree tb,int type,List<Edit> sorted,bool allowNested,Dictionary<string,int> changes,Func<bool> stop){
        var x=ta.Flat.Where(n=>n.Type==type).ToList();var y=tb.Flat.Where(n=>n.Type==type).ToList();
        if(x.Count!=y.Count)throw ProtectedFailure(ta.Version,type,0,null,null,"record count differs ("+x.Count+" vs "+y.Count+")",0);
        var p=new byte[65536];var q=new byte[65536];int unchanged=0,nestedVerified=0;
        for(int i=0;i<x.Count;i++){
            Cancel(stop);var old=x[i];var now=y[i];int start=FirstEditAtOrAfter(sorted,old.Pos),end=start;
            if(start>0&&sorted[start-1].Pos+sorted[start-1].Length>old.Pos)
                throw ProtectedFailure(ta.Version,type,i+1,old,now,"edit crosses protected record start",1);
            while(end<sorted.Count&&sorted[end].Pos<old.EndPos)end++;
            int count=end-start;
            if(count==0){
                if(old.Size!=now.Size)throw ProtectedFailure(ta.Version,type,i+1,old,now,"unplanned size change",0);
                a.Position=old.Pos;b.Position=now.Pos;
                long diff=CompareExact(a,b,old.Size,p,q,stop);
                if(diff>=0)throw ProtectedFailure(ta.Version,type,i+1,old,now,"unplanned byte change",0,diff);
                unchanged++;continue;
            }
            if(!allowNested||old.Children.Count==0)
                throw ProtectedFailure(ta.Version,type,i+1,old,now,"planned edit intersects protected leaf",count);
            long expectedSize=old.Size,cursor=old.Pos;
            int childIndex=0;
            for(int k=start;k<end;k++){
                var e=sorted[k];
                if(e.Pos<cursor||e.Pos+e.Length>old.EndPos)
                    throw ProtectedFailure(ta.Version,type,i+1,old,now,"overlapping or crossing edit",count,e.Pos-old.Pos);
                bool header=e.Pos==old.Pos+4&&e.Length==6&&e.Data.Length==6
                  &&(e.Data[0]|e.Data[1]<<8)==type
                  &&(uint)(e.Data[2]|e.Data[3]<<8|e.Data[4]<<16|e.Data[5]<<24)==now.Size;
                if(!header){
                    while(childIndex<old.Children.Count&&e.Pos>=old.Children[childIndex].EndPos)childIndex++;
                    if(childIndex>=old.Children.Count||e.Pos<old.Children[childIndex].Pos||e.Pos+e.Length>old.Children[childIndex].EndPos)
                        throw ProtectedFailure(ta.Version,type,i+1,old,now,"edit touches protected container metadata rather than child",count,e.Pos-old.Pos);
                }
                expectedSize+=e.Data.Length-e.Length;cursor=e.Pos+e.Length;
            }
            if(expectedSize!=now.Size)throw ProtectedFailure(ta.Version,type,i+1,old,now,"size differs from validated nested edit plan",count);
            a.Position=old.Pos;b.Position=now.Pos;
            for(int k=start;k<end;k++){
                var e=sorted[k];long pos=a.Position;
                long diff=CompareExact(a,b,e.Pos-pos,p,q,stop);
                if(diff>=0)throw ProtectedFailure(ta.Version,type,i+1,old,now,"unplanned byte change before nested edit",count,pos-old.Pos+diff);
                a.Position+=e.Length;
                if(e.Data.Length>0){
                    var actual=new byte[e.Data.Length];
                    if(ReadFull(b,actual,0,actual.Length)!=actual.Length||!Same(actual,0,e.Data))
                        throw ProtectedFailure(ta.Version,type,i+1,old,now,"nested replacement bytes differ",count,e.Pos-old.Pos);
                }
            }
            long finalPos=a.Position;long lastDiff=CompareExact(a,b,old.EndPos-finalPos,p,q,stop);
            if(lastDiff>=0||b.Position!=now.EndPos)throw ProtectedFailure(ta.Version,type,i+1,old,now,"unplanned tail or record boundary change",count,lastDiff>=0?(long?)(finalPos-old.Pos+lastDiff):null);
            nestedVerified++;
        }
        if(nestedVerified>0)changes["type"+type+"_nested_edits_verified"]=nestedVerified;
        return unchanged;
    }
    static string Hash(Stream s,Func<bool> stop){
        s.Position=0;using(var h=SHA256.Create()){var b=new byte[Chunk];int n;while((n=s.Read(b,0,b.Length))>0){Cancel(stop);h.TransformBlock(b,0,n,b,0);}h.TransformFinalBlock(new byte[0],0,0);return BitConverter.ToString(h.Hash).Replace("-","").ToLowerInvariant();}
    }
    static StageReport Step(string src,string dst,int year,Func<bool> stop){
        bool owned=false;
        try{using(var s=Open(src)){
            var t=Parse(src,s,stop);Need(t.Version==year,"Source profile changed.");
            int meshType=year==2027?93:year==2023?88:84;var mesh=t.Flat.Where(n=>n.Type==meshType).ToList();
            CheckMeshChildren(s,t,mesh,year,stop);
            Need(t.Roots[3].Children.Count>0,"Missing tool container.");
            var root=t.Roots[3].Children.Last();
            List<Node> auxiliary=new List<Node>();int embedded=0;
            HashSet<Node> tools;
            if(year==2027){
                tools=new HashSet<Node>(t.Flat.Where(n=>n.Type==15&&n.Children.Count>0));
                Need(tools.Contains(root)&&tools.Count==mesh.Count,"Unsupported 2027 tool container layout.");
            }else tools=IdentifyToolContainers(t,root,mesh,year,out auxiliary,out embedded);
            var containers=tools.ToList();
            if(year==2027){
                Need(t.Roots[3].Children.Select(n=>n.Type).SequenceEqual(new[]{12,10,15}),"Unknown 2027 root hierarchy.");
                Need(t.Flat.All(n=>new[]{1,2,4,5,6,10,12,13,15,19,93,1004}.Contains(n.Type)),"Unrecognized 2027 record type.");
                Need(containers.All(n=>n.Children.Count>=9&&n.Children[2].Type==93)&&root.Children.Count==9+3*(containers.Count-1),"Unexpected 2027 mesh/container relationship.");
                Need(!t.Flat.Any(n=>n.Type==13&&n.Children.Count!=0),"Unknown pre-existing 2027 tool container.");
            }
            if(year==2023)Check2023Meshes(s,t,mesh,stop);
            if(year==2021){Check2021Meshes(s,t,mesh,stop);CheckType19Profiles(s,t,stop);}
            var structuralDetails=StructuralDetails(s,t,mesh,year,stop);
            int nextYear=NextVersion(year);
            var edits=new List<Edit>{new Edit(0,92,Headers[nextYear])};var changes=new Dictionary<string,int>();
            if(embedded>0)changes["embedded_mesh_count"]=embedded;
            if(auxiliary.Count>0)changes["auxiliary_type13_preserved_experimental"]=auxiliary.Count;
            if(year==2022)foreach(var m in mesh)if(ObservedExtendedMesh(m,Gaps(m),412))Count(changes,"extended_mesh_profile_experimental");
            foreach(var n in t.Roots)PlanNode(s,n,year,root,tools,edits,changes,stop);
            if(year==2027)Need(CountOf(changes,"93_to_88")==mesh.Count&&CountOf(changes,"15_to_13")==mesh.Count&&CountOf(changes,"default_metadata_records_removed")==5*mesh.Count,"2027 mesh/container count mismatch.");
            else if(year==2023)Need(CountOf(changes,"88_to_84")==mesh.Count,"Mesh count mismatch.");
            else if(year==2022){
                if(CountOf(changes,"13_to_11")!=tools.Count||CountOf(changes,"root_extension_removed")!=tools.Count)
                    throw ToolGapFailure(s,root,root,Gaps(root),-1,-1,"Container count mismatch.",null,changes);
            }
            else Need(CountOf(changes,"84_to_75")==mesh.Count&&CountOf(changes,"19_to_18")==t.Flat.Count(n=>n.Type==19),"Mesh count mismatch.");
            var sortedEdits=edits.OrderBy(e=>e.Pos).ToList();
            s.Position=0;
            using(var output=new FileStream(dst,FileMode.CreateNew,FileAccess.Write,FileShare.None,Chunk,FileOptions.SequentialScan)){
                owned=true;byte[] buffer=new byte[Chunk];
                foreach(var edit in sortedEdits){
                    Copy(s,output,edit.Pos-s.Position,buffer,stop);s.Position+=edit.Length;
                    if(edit.Data.Length>0)output.Write(edit.Data,0,edit.Data.Length);
                }
                Copy(s,output,s.Length-s.Position,buffer,stop);output.Flush();
            }
            using(var o=Open(dst)){
                var checkedTree=Parse(dst,o,stop);Need(checkedTree.Version==nextYear&&checkedTree.Flat.Count==t.Flat.Count-CountOf(changes,"default_metadata_records_removed"),"Output record mismatch.");
                if(year==2023){
                    var targetMeshes=checkedTree.Flat.Where(n=>n.Type==84).ToList();
                    Need(targetMeshes.Count==mesh.Count,"Rebuilt 2022 mesh count mismatch.");
                    for(int i=0;i<mesh.Count;i++){
                        Cancel(stop);
                        var a=Gaps(mesh[i])[0];var b=Gaps(targetMeshes[i])[0];
                        Need(a.Length==420&&b.Length==412,"Rebuilt 2022 mesh prefix size mismatch.");
                        var oldPrefix=ReadAt(s,a.Pos,420);
                        var expected=new byte[412];
                        Buffer.BlockCopy(oldPrefix,0,expected,0,Mesh2023ExtensionOffset);
                        Buffer.BlockCopy(oldPrefix,Mesh2023ExtensionOffset+8,expected,Mesh2023ExtensionOffset,420-Mesh2023ExtensionOffset-8);
                        Need(Same(ReadAt(o,b.Pos,412),0,expected),"Rebuilt 2022 mesh prefix bytes changed.");
                        Count(changes,"2023_legacy_prefix_verified");
                    }
                }
                if(year==2022&&auxiliary.Count>0){
                    var preserved=checkedTree.Flat.Where(n=>n.Type==13&&n.Children.Count>0).ToList();
                    Need(preserved.Count==auxiliary.Count,"Auxiliary type-13 record count changed.");
                    var old=auxiliary.OrderBy(n=>n.Pos).ToList();
                    var vb1=new byte[65536];var vb2=new byte[65536];
                    for(int i=0;i<old.Count;i++){
                        Cancel(stop);Need(old[i].Size==preserved[i].Size,"Auxiliary type-13 record size changed.");
                        s.Position=old[i].Pos;o.Position=preserved[i].Pos;long left=old[i].Size;
                        while(left>0){Cancel(stop);int len=(int)Math.Min(left,vb1.Length);Need(ReadFull(s,vb1,0,len)==len&&ReadFull(o,vb2,0,len)==len,"Auxiliary record truncated.");
                            for(int j=0;j<len;j++)Need(vb1[j]==vb2[j],"Auxiliary type-13 data changed.");left-=len;}
                    }
                    changes["auxiliary_type13_verified"]=old.Count;
                }
                foreach(int protectedType in new[]{3,7,14}){
                    int count=VerifyProtected(s,t,o,checkedTree,protectedType,sortedEdits,protectedType==3||protectedType==14,changes,stop);
                    if(count>0)changes["unchanged_type"+protectedType]=count;
                }
                if(year==2027)Need(checkedTree.Flat.Count(n=>n.Type==88)==mesh.Count&&checkedTree.Flat.Count(n=>n.Type==13&&n.Children.Count>0)==mesh.Count&&!checkedTree.Flat.Any(n=>n.Type==93||n.Type==15),"Rebuilt 2023 structure mismatch.");
                return new StageReport{source=year,target=nextYear,mesh_groups=mesh.Count,record_count=checkedTree.Flat.Count,ignored_opaque_start_markers=t.IgnoredStart,ignored_opaque_end_markers=t.IgnoredEnd,unchanged_type6=VerifyProtected(s,t,o,checkedTree,6,sortedEdits,false,changes,stop),unchanged_type5=VerifyProtected(s,t,o,checkedTree,5,sortedEdits,true,changes,stop),unchanged_type12=VerifyProtected(s,t,o,checkedTree,12,sortedEdits,false,changes,stop),changes=changes,structural_details=structuralDetails};
            }
        }}catch(InvalidDataException e){
            if(owned)try{File.Delete(dst);}catch{}
            if(!e.Data.Contains("ZTL_DIAGNOSTIC"))e.Data["ZTL_DIAGNOSTIC"]=StageDiag(year,"stage_validation");
            var d=e.Data["ZTL_DIAGNOSTIC"] as Dictionary<string,object>;
            if(d!=null){d["stage_source"]=year;d["stage_target"]=NextVersion(year);d["stage_error"]=e.Message;d["phase"]=owned?"output_verification":"input_or_planning";}
            throw;
        }catch{if(owned)try{File.Delete(dst);}catch{}throw;}
    }
    internal static Report ConvertFile(string source,string output,int target,Func<bool> stop,Action<string> progress,bool recovery=true){
        Need(Path.GetExtension(source).Equals(".ztl",StringComparison.OrdinalIgnoreCase),"Only ZTL files are accepted.");
        Need(!File.Exists(output)&&!Directory.Exists(output),"Output path already exists."); 
        var intermediates=new List<string>();bool finalOwned=false;
        try{using(var original=Open(source)){
            int year=Version(original);Need(CanConvert(year,target),"Unsupported source or target profile.");
            int requested=target;target=ActualTarget(target);
            var report=new Report{source=year,target=target,requested_target=requested,experimental=year==2027,compatibility_bridge=requested!=target,source_sha256=Hash(original,stop),verification="Record structure and protected bytes verified; when protected containers include versioned children, only planned child edits and corresponding length changes are allowed. 2027 conversion is experimental; 2024–2026 requests export a 2023-format bridge, not native versions. Open in requested ZBrush to confirm model/feature compatibility.",runtime_verified=false,stages=new List<StageReport>()};
            if(target==2020&&year>=2021&&year<=2026){
                if(progress!=null)progress(year+" → 2020");
                StageReport direct;
                if(MidYear(year)) direct=MultiYear2020(source,output,year,report,stop,recovery);
                else{
                    try{
                        direct=year==2021?Step(source,output,year,stop):Direct2020(source,output,year,stop);
                        report.experimental=year!=2021||direct.changes.Any(k=>k.Value>0&&(k.Key.EndsWith("_experimental")||k.Key=="embedded_mesh_count"));
                        report.verification="Record structure and protected data checked. Confirm appearance and SubTools in ZBrush 2020.";
                    }catch(InvalidDataException ex){
                        var diag=ex.Data["ZTL_DIAGNOSTIC"] as Dictionary<string,object>;
                        if(!recovery||File.Exists(output)||(diag!=null&&diag.ContainsKey("phase")&&!Object.Equals(diag["phase"],"input_or_planning")))throw;
                        Cancel(stop);
                        if(progress!=null)progress(year+" → 2020 (Recovery)");
                        direct=MultiYear2020(source,output,year,report,stop,true);
                    }
                }
                finalOwned=true;report.stages.Add(direct);
                using(var result=Open(output))report.output_sha256=Hash(result,stop);
                Cancel(stop);return report;
            }
            if(target==2020&&year==2027){
                if(progress!=null)progress(year+" → 2020 (Adaptive Engine)");
                report.experimental=true;
                report.verification="Adaptive Engine: recognized semantic record roles and exact metadata layouts; protected child records verified. Runtime in ZBrush not verified. Unknown layouts are rejected, never silently discarded.";
                StageReport direct;
                try{direct=Direct2020(source,output,year,stop);}
                catch(InvalidDataException ex){
                    var diag=ex.Data["ZTL_DIAGNOSTIC"] as Dictionary<string,object>;
                    if(!recovery||year!=2027||diag==null||!Object.Equals(diag["phase"],"input_or_planning"))throw;
                    try{
                        if(!diag.ContainsKey("adaptive_unknown_profile_count"))throw;
                        if(progress!=null)progress("Auto Recovery 2027 → 2020");
                        direct=Recover2027(source,output,stop,report,ex);
                    }catch(InvalidDataException){
                        Cancel(stop);
                        if(progress!=null)progress("Best effort 2027 → 2020");
                        direct=Recover2027(source,output,stop,report,ex,true);
                    }
                }
                finalOwned=true;report.stages.Add(direct);
                using(var result=Open(output))report.output_sha256=Hash(result,stop);
                Cancel(stop);return report;
            }
            string current=source;
            for(int v=year;v>target;v=NextVersion(v)){
                Cancel(stop);int nextVersion=NextVersion(v);if(progress!=null)progress(v+" → "+nextVersion);
                string next=nextVersion==target?output:Path.Combine(Path.GetDirectoryName(output),".SmartZTL_"+Guid.NewGuid().ToString("N")+".ztl");
                var stage=Step(current,next,v,stop);if(nextVersion==target)finalOwned=true;else intermediates.Add(next);
                report.stages.Add(stage);
                if(CountOf(stage.changes,"extended_mesh_profile_experimental")>0||CountOf(stage.changes,"extended_descriptor_profile_experimental")>0||CountOf(stage.changes,"auxiliary_type13_preserved_experimental")>0||CountOf(stage.changes,"embedded_mesh_count")>0||CountOf(stage.changes,"2021_eight_pair_type19_experimental")>0){
                    if(!report.experimental)report.verification+=" Extended mesh/table variants from supplied structural reports are experimental; ZBrush runtime validation required.";
                    report.experimental=true;
                }
                if(current!=source&&intermediates.Contains(current)){try{File.Delete(current);if(!File.Exists(current))intermediates.Remove(current);}catch{}}
                current=next;
            }
            using(var result=Open(output))report.output_sha256=Hash(result,stop);
            Cancel(stop);return report;
        }}catch{if(finalOwned)try{File.Delete(output);}catch{}throw;}
        finally{foreach(var p in intermediates)try{File.Delete(p);}catch{}}
    }
}
