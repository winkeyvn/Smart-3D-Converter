using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;

internal static partial class ZtlEngine {
    // Direct target writer, based on independently saved 2020/2027 paired files.
    // Roles are derived from the tree, never from model filenames.
    static InvalidDataException DirectFailure(Stream s,Node n,int year,string reason){
        var d=RecordLayout(s,n);d["diagnostic_schema"]=7;d["adaptive_context"]=AdaptiveContext(s,n);d["stage_source"]=year;d["stage_target"]=2020;
        d["kind"]="direct_semantic_profile";d["stage_error"]=reason;
        return Detailed(reason,d);
    }
    static bool Types(Node n,params int[] t){return n.Children.Select(c=>c.Type).SequenceEqual(t);}
    static bool Lens(List<Gap> g,params long[] t){return g.Select(x=>x.Length).SequenceEqual(t);}
    static void DirectNeed(bool ok,Stream s,Node n,int year,string why){if(!ok)throw DirectFailure(s,n,year,why);}
    static void CutZero(Stream s,Node n,int year,Gap g,int offset,int count,List<Edit> edits){
        DirectNeed(At(s,g,offset,new byte[count]),s,n,year,"Nonzero extension in semantic metadata; refusing to remove data.");
        Del(edits,g.Pos+offset,count);
    }
    static int MeshRole(int year){return year==2027?93:year==2023?88:84;}
    static int ToolRole(int year){return year==2027?15:13;}
    static bool DirectToolShape(Node n,int year,bool root){
        int start=year==2027?9:4;
        if(n.Type!=ToolRole(year)||n.Children.Count<3||n.Children[0].Type!=13||n.Children[1].Type!=1||n.Children[2].Type!=MeshRole(year)||Gaps(n)[0].Length!=25)return false;
        if(year==2027){
            if(n.Children.Count<9||!n.Children.Take(9).Select(c=>c.Type).SequenceEqual(new[]{13,1,93,19,2,2,2,2,2}))return false;
        }else if(n.Children.Count>=4&&n.Children[3].Type!=19)return false;
        if(root){
            if(n.Children.Count<start||(n.Children.Count-start)%3!=0)return false;
            for(int i=start;i<n.Children.Count;i+=3)if(n.Children[i].Type!=12||n.Children[i+1].Type!=10||n.Children[i+2].Type!=ToolRole(year))return false;
        }else if(year==2027?n.Children.Count!=9:n.Children.Count!=3&&n.Children.Count!=4)return false;
        return true;
    }
    // Root table slots are parsed by descriptor boundaries, including a Folder
    // at descriptor #1 (the earlier parser incorrectly excluded this case).
    static int DirectRootDescriptors(Stream s,Node n,int year,List<Edit> edits,Dictionary<string,int> changes,Func<bool> stop,int tableStart=0){
        var g=Gaps(n);int first=tableStart!=0?tableStart:year==2027?9:4;int expected=1+(n.Children.Count-first)/3,count=0;
        for(int i=first;i<g.Count;i++){
            Cancel(stop);
            if((i-first)%3!=0){DirectNeed(g[i].Length==0,s,n,year,"Unexpected root table gap.");continue;}
            DirectNeed(g[i].Length<=16*1024*1024,s,n,year,"Oversized descriptor table.");
            var b=ReadAt(s,g[i].Pos,(int)g[i].Length);int p=0;
            if(i==first){
                if(year==2027){DirectNeed(Same(b,0,Hex("000b000000"))||Same(b,0,new byte[5]),s,n,year,"Unknown 2027 descriptor prefix.");p=5;}
                else{DirectNeed(b.Length>=8&&Same(b,0,new byte[4])&&(Same(b,4,Hex("0b000000"))||Same(b,4,new byte[4])),s,n,year,"Unknown descriptor prefix.");p=8;}
            }
            while(p<b.Length){
                DirectNeed(b.Length-p>=22&&b[p+7]==0,s,n,year,"Invalid descriptor header.");
                int end=Array.IndexOf(b,(byte)0,p+8);
                DirectNeed(end>=0&&end-(p+8)<=4096,s,n,year,"Unterminated descriptor name.");
                int slot=end+6;
                if(!DescriptorPadding(b,slot,year,i==g.Count-1)){
                    int f=end+1,fe=f<b.Length?Array.IndexOf(b,(byte)0,f):-1;
                    int k=fe+5;bool valid=fe>f&&fe-f<=4096&&k+8<=b.Length;
                    if(valid)for(int j=f;j<fe;j++)if(b[j]<32||b[j]==127){valid=false;break;}
                    uint word=valid?(uint)(b[k-4]|b[k-3]<<8|b[k-2]<<16|b[k-1]<<24):0;
                    bool boundary=valid&&(k+8==b.Length?i==g.Count-1:Same(b,k+8,Hex("000b000000")));
                    DirectNeed(valid&&boundary&&word>0&&word<=(uint)expected&&DescriptorPadding(b,k,year,i==g.Count-1),s,n,year,"Unknown Folder descriptor metadata.");
                    slot=k;Count(changes,"folder_descriptor_preserved");
                }
                if(Same(b,slot,new byte[8]))Count(changes,"descriptor_zero_slot_experimental");
                Del(edits,g[i].Pos+slot,8);count++;p=slot+8;
                if(p==b.Length){DirectNeed(i==g.Count-1,s,n,year,"Missing descriptor separator.");break;}
                DirectNeed(Same(b,p+1,Hex("0b000000")),s,n,year,"Unknown descriptor separator.");p+=5;
            }
        }
        DirectNeed(count==expected,s,n,year,"Descriptor count does not match SubTool count.");
        changes["subtool_descriptor_count"]=count;
        return 8*count;
    }
    static bool IsLayerGroup(Node n,int year){
        if(n.Type!=3||n.Children.Count<2||n.Parent==null||n.Parent.Type!=MeshRole(year))return false;
        int i=0;while(i+1<n.Children.Count&&n.Children[i].Type==12&&Auxiliary13(n.Children[i+1]))i+=2;
        if(i==0)return false;var g=Gaps(n);
        if(g[0].Length!=8)return false;
        if(i==n.Children.Count){
            return g.Skip(1).Take(g.Count-2).All(x=>x.Length==0)&&g.Last().Length==1;
        }
        return n.Children.Count-i==4&&n.Children.Skip(i).Select(c=>c.Type).SequenceEqual(new[]{13,1,MeshRole(year),19})
            &&g[i].Length==5&&g.Skip(1).Where((x,j)=>j+1!=i).All(x=>x.Length==0);
    }
    static int DirectLayer(Stream s,Node n,int year,List<Edit> edits){
        var g=Gaps(n);
        if(Lens(g,105,0,88)){
            // Native 2020 has flag bytes at 54 and 73 instead of 55 and 75.
            // One zero occurs before each flag, one after the second. Removing
            // three contiguous zeros moves the first flag by too much.
            DirectNeed(At(s,g[2],55,new byte[]{1})&&At(s,g[2],75,new byte[]{1}),s,n,year,"Unknown single-pair layer flag positions.");
            foreach(int k in new[]{54,74,87})CutZero(s,n,year,g[2],k,1,edits);
            return 3;
        }
        if(Lens(g,107,0,60,0,20,0,6)){
            foreach(int i in new[]{0,2,4}){int k=(int)g[i].Length-2;DirectNeed(At(s,g[i],k+1,new byte[]{1}),s,n,year,"Unknown layer flag boundary.");CutZero(s,n,year,g[i],k,1,edits);}
            return 3;
        }
        throw DirectFailure(s,n,year,"Unsupported Sculpting Layer payload layout (native reference needed).");
    }
    static int DirectMesh(Stream s,Node n,int year,List<Edit> edits,Dictionary<string,int> changes){
        var g=Gaps(n);int shift=year==2027?45:0,tailMore=year==2027?4:0,prefix=year==2027?465:year==2023?420:412;
        DirectNeed(g[0].Length==prefix&&n.Children.Count>=5&&n.Children.Take(5).Select(c=>c.Type).SequenceEqual(new[]{2,13,4,13,4})&&g[1].Length==1&&g[2].Length==0&&g[3].Length==1&&g[4].Length==0,s,n,year,"Unknown base mesh role.");
        DirectNeed(At(s,g[0],shift+128,Legacy2021Ext24)||At(s,g[0],shift+128,Legacy2021Ext24FlagZero),s,n,year,"Unknown 24-byte mesh extension.");
        DirectNeed(At(s,g[0],shift+260,Legacy2021Ext4),s,n,year,"Unknown four-byte mesh extension.");
        int removed=28;
        if(year==2027){
            Guid id;DirectNeed(Guid.TryParseExact(Encoding.ASCII.GetString(ReadAt(s,g[0].Pos,36)),"D",out id)&&At(s,g[0],36,new byte[1])&&At(s,g[0],41,new byte[4]),s,n,year,"Unknown 2027 mesh UUID/metadata.");
            Del(edits,g[0].Pos,45);removed+=45;
        }
        if(year==2027||year==2023){DirectNeed(At(s,g[0],shift+364,Legacy2023Ext8),s,n,year,"Unknown eight-byte mesh extension.");Del(edits,g[0].Pos+shift+364,8);removed+=8;}
        Del(edits,g[0].Pos+shift+128,24);Del(edits,g[0].Pos+shift+260,4);
        // Independent native pairs establish the exact end-state gaps. Select by
        // presence and location of feature records; delete only known zero bytes.
        int last=g.Count-1;
        if(ApplyLearnedMesh(s,n,year,g,edits,changes)){ /* exact native-pair gap rule */ }
        else if(Types(n,2,13,4,13,4)&&g[last].Length==48+tailMore){
            CutZero(s,n,year,g[last],0,7+tailMore,edits);Count(changes,"mesh_basic");
        }else if(Types(n,2,13,4,13,4,13,4)&&g[5].Length==4&&g[6].Length==0&&g[last].Length==44+tailMore){
            CutZero(s,n,year,g[last],0,7+tailMore,edits);Count(changes,"mesh_morph");
        }else if(Types(n,2,13,4,13,4,13,3)&&g[5].Length==13&&g[6].Length==0&&g[last].Length==35+tailMore){
            DirectNeed(IsLayerGroup(n.Children[6],year),s,n,year,"Unknown layer group hierarchy.");
            CutZero(s,n,year,g[5],0,3,edits);CutZero(s,n,year,g[last],0,4+tailMore,edits);Count(changes,"mesh_layer");
        }else if(Types(n,2,13,4,13,4,13,4,13,3)&&g[5].Length==4&&g[6].Length==0&&g[7].Length==9&&g[8].Length==0&&g[last].Length==35+tailMore){
            DirectNeed(IsLayerGroup(n.Children[8],year),s,n,year,"Unknown layer group hierarchy.");
            CutZero(s,n,year,g[7],0,3,edits);CutZero(s,n,year,g[last],0,4+tailMore,edits);Count(changes,"mesh_morph_layer_experimental");
        }else if(Types(n,2,13,4,13,4,12,1,10)&&g[5].Length==(year==2027?35:32)&&g[6].Length==0&&g[7].Length==0&&g[last].Length==(year==2027?17:16)){
            CutZero(s,n,year,g[5],0,year==2027?10:7,edits);if(year==2027)CutZero(s,n,year,g[last],0,1,edits);Count(changes,"mesh_texture_uv");
        }else if(Types(n,2,13,4,13,4,13,4,12,1,10)&&g[5].Length==4&&g[6].Length==0&&g[7].Length==(year==2027?31:28)&&g[8].Length==0&&g[9].Length==0&&g[last].Length==(year==2027?17:16)){
            CutZero(s,n,year,g[7],0,year==2027?10:7,edits);if(year==2027)CutZero(s,n,year,g[last],0,1,edits);Count(changes,"mesh_morph_texture_experimental");
        }else if(year==2027&&ExtraBuffers(s,n,g)){
            CutZero(s,n,year,g[last],0,11,edits);Count(changes,"extra_mesh_buffers_preserved_experimental");
        }else throw DirectFailure(s,n,year,"Unknown optional mesh feature; unable to isolate safely.");
        return removed+7+tailMore;
    }
    static long DirectNode(Stream s,Node n,int year,Node root,HashSet<Node> tools,List<Edit> edits,Dictionary<string,int> changes,Func<bool> stop){
        Cancel(stop);int type=n.Type;long removed=0;int skip=0;
        if(type==MeshRole(year)){removed+=DirectMesh(s,n,year,edits,changes);type=75;Count(changes,"mesh_to_75");}
        else if(tools.Contains(n)){
            var g=Gaps(n);type=11;Count(changes,"subtool_container_to_11");
            if(year==2027){
                DirectNeed(g[4].Length==7&&At(s,g[4],0,Hex("00000003000000"))&&g.Skip(5).Take(4).All(x=>x.Length==0),s,n,year,"Unknown 2027 tool wrapper.");
                Del(edits,g[4].Pos+3,4);removed+=4;skip=5;
                for(int i=4;i<9;i++){
                    Node c=n.Children[i];DirectNeed(c.Children.Count==0&&c.Size==22&&Same(ReadAt(s,c.Start,8),0,Hex("ffffffff00000000")),s,n,year,"Nondefault 2027 metadata cannot be discarded.");
                    Del(edits,c.Pos,c.Size);removed+=c.Size;Count(changes,"default_metadata_records_removed");
                }
                if(n!=root&&g[9].Length!=0)removed+=AdaptiveNestedDescriptor(s,n,year,g[9],edits,changes);
            }else if(n!=root){
                DirectNeed(g.Skip(1).Take(g.Count-2).All(x=>x.Length==0)&&g.Last().Length==3,s,n,year,"Unsupported nested tool metadata.");
            }
            if(n==root)removed+=DirectRootDescriptors(s,n,year,edits,changes,stop);
        }else if(type==19){
            var g=Gaps(n);int profile=Type19Profile(s,n,g);DirectNeed(profile!=0&&n.Children.Count>=2&&n.Children.Count%2==0&&n.Children.Where((c,i)=>i%2==0).All(c=>c.Type==13&&c.Children.Count==0)&&n.Children.Where((c,i)=>i%2==1).All(c=>c.Type==4),s,n,year,"Unknown texture-list extension.");
            CutZero(s,n,year,g[0],0,4,edits);removed+=4;type=18;Count(changes,"texture_to_18");
        }else if(type==3){DirectNeed(IsLayerGroup(n,year),s,n,year,"Unrecognized Sculpting Layer group.");Count(changes,"layer_group");}
        else if(type==13&&n.Children.Count>0){
            DirectNeed(Auxiliary13(n)&&n.Parent!=null&&IsLayerGroup(n.Parent,year),s,n,year,"Unknown auxiliary record role.");
            removed+=DirectLayer(s,n,year,edits);type=11;Count(changes,"layer_payload_to_11");
        }else if(!new[]{1,2,4,5,6,10,12,13,1004}.Contains(type))
            throw DirectFailure(s,n,year,"Unknown version-specific record; native pair required.");
        for(int i=0;i<n.Children.Count;i++){if(skip>0&&i>=4&&i<9)continue;removed+=DirectNode(s,n.Children[i],year,root,tools,edits,changes,stop);}
        if(removed>0||type!=n.Type){long size=n.Size-removed;Need(size>=14&&size<=uint.MaxValue,"Invalid rebuilt size.");edits.Add(new Edit(n.Pos+4,6,new[]{(byte)type,(byte)(type>>8),(byte)size,(byte)(size>>8),(byte)(size>>16),(byte)(size>>24)}));}
        return removed;
    }
    static StageReport Direct2020(string src,string dst,int year,Func<bool> stop){
        bool owned=false;
        try{using(var s=Open(src)){
            var t=Parse(src,s,stop);
            var root=t.Roots[3].Children.Last();
            DirectNeed(t.Roots[3].Children.Select(n=>n.Type).SequenceEqual(new[]{12,10,ToolRole(year)}),s,root,year,"Unknown root tool record layout.");
            DirectNeed(DirectToolShape(root,year,true),s,root,year,"Unknown direct root tool hierarchy.");
            var tools=new HashSet<Node>{root};int first=year==2027?9:4;
            for(int i=first+2;i<root.Children.Count;i+=3){Node n=root.Children[i];DirectNeed(DirectToolShape(n,year,false),s,n,year,"Unknown primary SubTool container.");tools.Add(n);}
            var mesh=t.Flat.Where(n=>n.Type==MeshRole(year)).ToList();var primary=new HashSet<Node>(tools.Select(n=>n.Children[2]));
            var unseen=new List<Dictionary<string,object>>();InvalidDataException firstFailure=null;var unseenKeys=new HashSet<string>();
            foreach(var m in mesh){
                Cancel(stop);
                try{
                    DirectNeed(primary.Contains(m)||(m.Parent!=null&&IsLayerGroup(m.Parent,year)&&m.Parent.Children[m.Parent.Children.Count-2]==m),s,m,year,"Unknown embedded mesh role.");
                    DirectMesh(s,m,year,new List<Edit>(),new Dictionary<string,int>());
                }catch(InvalidDataException e){
                    if(firstFailure==null)firstFailure=e;
                    string key=(m.Parent==null?-1:m.Parent.Type)+"|"+String.Join(",",m.Children.Select(c=>c.Type))+"|"+String.Join(",",Gaps(m).Select(x=>x.Length))+"|"+e.Message;
                    if(unseenKeys.Add(key)&&unseen.Count<32){
                        var diag=e.Data["ZTL_DIAGNOSTIC"] as Dictionary<string,object>;if(diag!=null){
                            // Copy before attaching the aggregate to avoid a circular JSON graph.
                            var copy=new Dictionary<string,object>(diag);SaveAdaptiveObservation(copy);unseen.Add(copy);
                        }
                    }
                }
            }
            if(firstFailure!=null){var diag=firstFailure.Data["ZTL_DIAGNOSTIC"] as Dictionary<string,object>;if(diag!=null){diag["adaptive_unknown_profile_count"]=unseenKeys.Count;diag["adaptive_unknown_profiles"]=unseen;}throw firstFailure;}
            var edits=new List<Edit>{new Edit(0,92,Headers[2020])};var changes=new Dictionary<string,int>();
            foreach(var n in t.Roots)DirectNode(s,n,year,root,tools,edits,changes,stop);
            Need(CountOf(changes,"mesh_to_75")==mesh.Count&&CountOf(changes,"subtool_container_to_11")==tools.Count&&CountOf(changes,"texture_to_18")==t.Flat.Count(n=>n.Type==19),"Direct role count mismatch.");
            var sorted=edits.OrderBy(x=>x.Pos).ToList();s.Position=0;using(var o=new FileStream(dst,FileMode.CreateNew,FileAccess.Write,FileShare.None,Chunk,FileOptions.SequentialScan)){owned=true;var buf=new byte[Chunk];foreach(var e in sorted){Copy(s,o,e.Pos-s.Position,buf,stop);s.Position+=e.Length;if(e.Data.Length>0)o.Write(e.Data,0,e.Data.Length);}Copy(s,o,s.Length-s.Position,buf,stop);}
            using(var o=Open(dst)){
                var result=Parse(dst,o,stop);
                Need(result.Version==2020&&result.Flat.Count==t.Flat.Count-CountOf(changes,"default_metadata_records_removed"),"Direct output record count mismatch.");
                Need(result.Flat.Count(n=>n.Type==75)==mesh.Count&&result.Flat.Count(n=>n.Type==18)==CountOf(changes,"texture_to_18")&&result.Flat.Count(n=>n.Type==11)==tools.Count+CountOf(changes,"layer_payload_to_11"),"Direct output role count mismatch.");
                foreach(int ty in new[]{1,3,4,10}){int c=VerifyProtected(s,t,o,result,ty,sorted,ty==3||ty==10,changes,stop);changes["verified_type"+ty]=c;}
                return new StageReport{source=year,target=2020,mesh_groups=mesh.Count,record_count=result.Flat.Count,ignored_opaque_start_markers=t.IgnoredStart,ignored_opaque_end_markers=t.IgnoredEnd,unchanged_type6=VerifyProtected(s,t,o,result,6,sorted,false,changes,stop),unchanged_type5=VerifyProtected(s,t,o,result,5,sorted,true,changes,stop),unchanged_type12=VerifyProtected(s,t,o,result,12,sorted,false,changes,stop),changes=changes,structural_details=StructuralDetails(s,t,mesh,year,stop)};
            }
        }}catch(InvalidDataException e){
            if(owned)try{File.Delete(dst);}catch{}
            var d=e.Data["ZTL_DIAGNOSTIC"] as Dictionary<string,object>;
            if(d==null){d=StageDiag(year,"direct_validation");e.Data["ZTL_DIAGNOSTIC"]=d;}
            d["stage_source"]=year;d["stage_target"]=2020;d["stage_error"]=e.Message;d["phase"]=owned?"output_verification":"input_or_planning";if(!owned)SaveAdaptiveObservation(d);throw;
        }catch{if(owned)try{File.Delete(dst);}catch{}throw;}
    }
}
