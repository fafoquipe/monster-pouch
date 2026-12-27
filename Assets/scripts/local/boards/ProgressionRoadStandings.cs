using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local.Boards
{
    public sealed partial class ProgressionRoadScreen
    {
        // The summit belongs to the road scroll. No network request for an unseen chapter.
        Func<CancellationToken,Task<GlobalStandings>> readStandings;
        CancellationTokenSource tableRead;
        RectTransform summit,tableBody;
        GlobalStandings standings;
        int tablePage;
        bool tableFailure;
        float tableWidth,tableRefreshAt;
        const int TablePageSize=5;
        const float TableRow=62,TableHeight=TableRow*TablePageSize+168;

        static Sprite RankingEmblem()=>Resources.Load<Sprite>("MonsterPouch/UI/Lobby/global-top");
        bool HasSummit=>readStandings!=null&&tutorialReturn==null;
        void SummitShortcut(RectTransform header,float width)
        {
            if(!HasSummit)return;
            var target=Empty(header,"Go to global standings",new Rect(width-102,26,56,54));
            var face=target.gameObject.AddComponent<LobbyControlFace>();
            face.Fill=new Color32(31,90,118,255);face.raycastTarget=true;
            var button=target.gameObject.AddComponent<Button>();button.targetGraphic=face;
            Art(target,RankingEmblem(),new Rect(5,1,46,46),"Global icon");
            button.onClick.AddListener(()=>
            {
                if(scroll==null||summit==null||!isActiveAndEnabled)return;
                PlayUiSound?.Invoke("UI_seleccionar");
                scroll.StopMovement();
                scroll.verticalNormalizedPosition=1f;
                PollSummit();
            });
        }
        float BuildSummit(float width)
        {
            if(!HasSummit)return 0;
            tableWidth=width;
            summit=Box(content,"Global standings",new Rect(0,0,width,TableHeight),new Color32(26,68,88,255),false);
            float span=Mathf.Min(width-20,255);var track=Empty(summit,"Summit title",new Rect((width-span)/2,8,span,56));
            Art(track,RankingEmblem(),new Rect(0,-4,60,60),"Global ranking emblem");
            Label(track,"Standings title",T("TOP GLOBAL","GLOBAL TOP"),new Rect(63,0,span-63,54),28,true,Gold,true);
            RenderStandings();
            return TableHeight;
        }
        void PollSummit()
        {
            if(summit==null||readStandings==null||scroll==null||content.anchoredPosition.y>TableHeight||
                tableRead!=null||Time.unscaledTime<tableRefreshAt||tableFailure)return;
            LoadStandings();
        }
        void CancelStandings()
        {
            var old=tableRead;tableRead=null;old?.Cancel();readStandings=null;standings=null;
        }
        async void LoadStandings()
        {
            if(summit==null||readStandings==null||tableRead!=null)return;
            var stop=tableRead=new CancellationTokenSource();tableFailure=false;
            if(standings==null)RenderStandings();
            try
            {
                var next=await readStandings(stop.Token);
                if(this==null||!ReferenceEquals(stop,tableRead)||stop.IsCancellationRequested)return;
                standings=next;tableFailure=next==null;
            }
            catch(Exception)
            {
                if(this!=null&&ReferenceEquals(stop,tableRead)){tableFailure=true;standings=null;}
            }
            finally
            {
                if(this!=null&&ReferenceEquals(stop,tableRead))
                {
                    tableRead=null;tableRefreshAt=Time.unscaledTime+45;
                    if(isActiveAndEnabled&&summit!=null)RenderStandings();
                }
                stop.Dispose();
            }
        }
        void SummitTab(string name,Rect bounds,string caption,bool active,Action action)
        {
            var root=Empty(tableBody,name,bounds);
            var face=root.gameObject.AddComponent<LobbyControlFace>();face.raycastTarget=true;
            if(active){face.Fill=Gold;face.Edge=new Color32(124,78,31,255);face.Shine=Paper;}
            var button=root.gameObject.AddComponent<Button>();button.targetGraphic=face;button.transition=Selectable.Transition.None;
            button.onClick.AddListener(()=>{PlayUiSound?.Invoke("UI_seleccionar");action();});
            Label(root,"Tab title",caption,new Rect(4,0,bounds.width-8,bounds.height-4),18,true,active?Ink:Paper,true);
        }
        void RenderStandings()
        {
            if(summit==null)return;
            if(tableBody!=null){tableBody.gameObject.SetActive(false);Destroy(tableBody.gameObject);}
            float w=tableWidth;
            tableBody=Empty(summit,"Standings page",new Rect(0,0,w,TableHeight));
            Label(tableBody,"League",T("Campo Real · 1.500+","Royal Court · 1,500+"),new Rect(12,58,w-24,29),17,true,Paper,true);
            if(standings==null)
            {
                if(tableFailure)SummitTab("Rankings retry",new Rect(48,212,w-96,55),T("REINTENTAR","RETRY"),true,LoadStandings);
                else Label(tableBody,"Rankings loading","…",new Rect(20,186,w-40,62),28,true,Paper,true);
                return;
            }
            var list=standings.Entries;
            if(list.Length==0)
            {
                Art(tableBody,TrophyPlatformArtwork.Trophy("royal"),new Rect((w-120)/2,125,120,120),"Top global cup");
                Label(tableBody,"Empty rankings",T("Aún no hay jugadores en Campo Real.","No players have reached Royal Court yet."),
                    new Rect(38,250,w-76,86),21,true,Paper,true);
                return;
            }
            int pages=(list.Length+TablePageSize-1)/TablePageSize;
            tablePage=Mathf.Clamp(tablePage,0,pages-1);
            int place=0,myPlace=0;
            for(int i=0;i<list.Length;i++)
            {
                var member=list[i];
                if(i==0||list[i-1].Trophies!=member.Trophies)place=i+1;
                bool me=member.Id==standings.Self;if(me)myPlace=place;
                if(i/TablePageSize!=tablePage)continue;
                float rw=w-24;
                var row=Empty(tableBody,"Standing "+i,new Rect(12,94+TableRow*(i%TablePageSize),rw,TableRow-4));
                var face=row.gameObject.AddComponent<LobbyControlFace>();face.raycastTarget=false;
                face.Fill=me?new Color32(26,123,113,255):new Color32(32,52,74,255);
                Label(row,"Rank",place.ToString(),new Rect(3,0,40,54),20,true,place<=3?Gold:Paper,true);
                var avatar=Empty(row,"Profile",new Rect(45,5,44,44)).gameObject.AddComponent<PlayerAvatarGraphic>();
                if(!avatar.Configure(LobbyAvatarSelection.PublicIcon(member.Avatar)))avatar.Configure(LobbyAvatarSelection.DefaultId);
                var name=Label(row,"Member",member.Name,new Rect(97,1,rw-202,52),21,true);name.resizeTextMinSize=11;
                Art(row,TrophyPlatformArtwork.Trophy(FactionTrophyProgress.For(member.Trophies).Current),new Rect(rw-107,9,36,36));
                var score=Label(row,"Score",member.Trophies.ToString("N0"),new Rect(rw-70,1,64,52),21,true,Gold,true);
                score.resizeTextMinSize=10;
            }
            float y=98+TableRow*Math.Min(list.Length,TablePageSize);
            if(pages>1&&tablePage>0)SummitTab("Previous ranks",new Rect(12,y,48,43),"<",false,()=>{tablePage--;RenderStandings();});
            if(pages>1&&tablePage+1<pages)SummitTab("Next ranks",new Rect(w-60,y,48,43),">",false,()=>{tablePage++;RenderStandings();});
            string rank=myPlace>0?T("Tu puesto  #","Your rank  #")+myPlace:"";
            Label(tableBody,"Your rank",rank,new Rect(63,y,w-126,40),17,true,Gold,true);
        }
    }
}
