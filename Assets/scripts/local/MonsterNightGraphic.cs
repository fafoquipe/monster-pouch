#if !ERONYA_BOT_BETA
using UnityEngine;
using UnityEngine.UI;
using static UnityEngine.Mathf;

namespace MonsterPouch.Local
{
    // Portrait staging of the clearing in Viento y fuego. Scenery is a static
    // mesh. Only the front light pass redraws during the two second shot.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MonsterNightGraphic:MaskableGraphic
    {
        string id;
        bool backdrop;
        float time,scale;
        Vector2 origin;
        VertexHelper mesh;
        static readonly Color Ink=Rgb(0x03051a),Gold=Rgb(0xffd459),Aqua=Rgb(0x71f4ed);
        static Color Rgb(int rgb,float alpha=1)=>new Color(((rgb>>16)&255)/255f,((rgb>>8)&255)/255f,(rgb&255)/255f,alpha);
        static Color Alpha(Color value,float a){value.a=Clamp01(a);return value;}
        static float Ramp(float a,float b,float t)=>SmoothStep(0,1,InverseLerp(a,b,t));
        static float Pulse(float t,float at,float width){float x=(t-at)/width;return Exp(-x*x);}
        static float Seed(int i)=>Repeat(Sin(i*12.9898f+91.17f)*12371.24f,1);
        static Vector2 P(float x,float y)=>new Vector2(x,y);
        static Vector2 Polar(float r)=>new Vector2(Cos(r),Sin(r));
        public static float Scale(Rect rect)=>Max(.05f,Min(rect.width/540f,rect.height/740f));

        public void Setup(string character,bool scenery)
        {useLegacyMeshGeneration=false;id=character;backdrop=scenery;raycastTarget=false;SetAllDirty();}
        public void Frame(float seconds){time=seconds;SetVerticesDirty();}

        public static void Position(string id,float t,out Vector2 pivot,out float size,out float density)
        {
            pivot=Vector2.zero;size=302;density=1;
            switch(id)
            {
                case "anuik":
                    float rise=Ramp(.04f,.63f,t);
                    size=Lerp(420,312,Ramp(.82f,2.16f,t));
                    pivot=P(7*(1-rise),-size*.06f-126*(1-rise)+3*Sin(4*t));break;
                case "kazuru":
                    density=Ramp(.76f,1.26f,t);size=282+13*Ramp(1.2f,2.3f,t);
                    pivot=P(0,-13-22*(1-density));break;
                case "popow":
                    density=Ramp(1.13f,1.65f,t);size=216+104*Ramp(1.08f,1.87f,t);
                    pivot=P(0,-155+size*.5f);break;
                case "bugaloo":
                    density=Ramp(.61f,1.24f,t);pivot=P(0,-40+41*density+6*Sin(4*t));break;
                case "sepora":
                    density=Ramp(.51f,.95f,t);pivot=P(0,-35*(1-density)+5*Sin(t*4));break;
                case "tauris":
                    density=Ramp(.21f,.75f,t);size=248+61*Ramp(.4f,1.3f,t)+90*Pulse(t,1.48f,.19f);
                    pivot=P(0,-size*.115f+6*Sin(14*t)*Pulse(t,1.57f,.14f));break;
            }
        }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();if(string.IsNullOrEmpty(id))return;
            mesh=vh;var rect=rectTransform.rect;scale=Scale(rect);origin=rect.center;
            if(backdrop)Scenery(rect.width/(2*scale),rect.height/(2*scale));
            else if(time>=0)Signs();
            mesh=null;
        }
        void V(Vector2 point,Color tint)=>mesh.AddVert(origin+point*scale,tint,Vector2.zero);
        void Tri(Vector2 a,Vector2 b,Vector2 c,Color tint)
        {int n=mesh.currentVertCount;V(a,tint);V(b,tint);V(c,tint);mesh.AddTriangle(n,n+1,n+2);}
        void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color low,Color high)
        {
            int n=mesh.currentVertCount;V(a,low);V(b,low);V(c,high);V(d,high);
            mesh.AddTriangle(n,n+1,n+2);mesh.AddTriangle(n,n+2,n+3);
        }
        void Band(float half,float y,float top,Color low,Color high)=>
            Quad(P(-half,y),P(half,y),P(half,top),P(-half,top),low,high);
        void Line(Vector2 a,Vector2 b,float half,Color tint)
        {
            var offset=P(a.y-b.y,b.x-a.x).normalized*half;
            Quad(a-offset,a+offset,b+offset,b-offset,tint,tint);
        }
        void Oval(Vector2 p,float rx,float ry,Color center,Color edge,float angle=0,int count=24)
        {
            if(center.a<=0&&edge.a<=0)return;
            int n=mesh.currentVertCount;V(p,center);
            var x=Polar(angle);var y=P(-x.y,x.x);
            for(int j=0;j<count;j++)
            {
                float a=j*2*PI/count;
                V(p+rx*Cos(a)*x+ry*Sin(a)*y,edge);
                mesh.AddTriangle(n,n+1+j,n+1+(j+1)%count);
            }
        }
        void Dot(Vector2 p,float rx,float ry,Color color,float angle=0,int count=24)=>Oval(p,rx,ry,color,color,angle,count);
        void Light(Vector2 p,float rx,float ry,Color color,float power)
        {
            if(power<=.001f)return;
            // Layer smaller falloffs inside the outer halo to keep the silhouette readable.
            Oval(p,rx,ry,Alpha(color,power*.06f),Alpha(color,0),0,24);
            Oval(p,rx*.71f,ry*.71f,Alpha(color,power*.19f),Alpha(color,0),0,20);
            Oval(p,rx*.46f,ry*.46f,Alpha(color,power*.58f),Alpha(color,0),0,20);
            Oval(p,rx*.22f,ry*.22f,Alpha(color,power*.53f),Alpha(color,0),0,16);
        }
        void Star(Vector2 p,float r,Color tint)
        {
            if(r<=0)return;
            for(int i=0;i<4;i++)
            {
                var dir=Polar(i*PI*.5f);var cross=P(-dir.y,dir.x);
                Tri(p+dir*r,p+cross*r*.23f,p-cross*r*.23f,tint);
            }
        }
        void Leaf(Vector2 p,float size,float angle,Color a,Color b)
        {
            var dir=Polar(angle)*size;var normal=P(-dir.y,dir.x);
            var tip=p+dir;
            var l=p+dir*.31f;var r=p+dir*.63f;
            Quad(p,l+normal*.155f,r+normal*.133f,tip,a,a);
            Quad(p,l-normal*.16f,r-normal*.14f,tip,b,b);
        }
        void Bush(Vector2 p,float size,Color face,Color rim,int seed)
        {
            Dot(p+Vector2.up*2,size,.70f*size,rim);
            Dot(p,size,.70f*size,face);
            for(int i=0;i<18;i++)
            {
                float t=i*.18f;
                var u=p+P(Cos(t)*.82f,Sin(t)*.53f)*size;
                Leaf(u,size*(.22f+.38f*Seed(seed+i)),t+.36f*Sin(i*45),rim,Color.Lerp(rim,face,.48f));
            }
        }
        void Crescent(Vector2 center,float r,Color tint,float tilt)
        {
            var x=Polar(tilt);var y=P(-x.y,x.x);
            Vector2 a=Vector2.zero,b=Vector2.zero;
            for(int j=0;j<=36;j++)
            {
                float k=j/36f;
                float h=(k-.5f)*PI;
                var c=center+r*(Sin(h)*y-Cos(h)*x);
                var d=center+r*(Sin(h)*y-.47f*Cos(h)*x);
                if(j>0)Quad(a,b,d,c,tint,tint);
                a=c;b=d;
            }
        }
        void Scenery(float x,float y)
        {
            x+=2;y+=2;
            Band(x,-y,0,Ink,Rgb(0x173253));
            Band(x,0,245,Rgb(0x376e91),Rgb(0x12234c));
            Band(x,245,y,Rgb(0x12234c),Rgb(0x03051a));
            for(int j=0;j<92;j++)
            {
                var p=P(x*(Seed(j+77)*2-1),46+Seed(j+166)*330);
                float r=.42f+Seed(j+6)*.95f;
                Dot(p,r,r,Rgb(0xc3e7ff,.28f+.53f*Seed(4*j)),0,6);
            }
            if(id!="bugaloo")
            {
                var moon=P(69,259);
                Light(moon,147,143,Rgb(0x78bbff),.45f);
                Crescent(moon,33,Rgb(0xd9f8ff),.64f);
            }
            for(int row=0;row<2;row++)
            {
                var col=row==0?Rgb(0x204567):Rgb(0x102845);
                for(int i=0;i<=38;i++)
                {
                    float px=(i/19f-1)*x;
                    float h=63+88*Seed(i+row*48)+Abs(px)*.3f;
                    float ground=-16-row*37;
                    for(int j=0;j<4;j++)
                    {
                        float r=h*(.08f+.043f*j);
                        float top=ground+h*(1-j*.21f);
                        Tri(P(px,top),P(px-r,top-h*.45f),P(px+r,top-h*.45f),col);
                    }
                }
            }
            Light(P(0,36),383,196,Rgb(0x5dd3ff),.36f);
            for(int i=0;i<18;i++)
            {
                float px=x*(i/8.5f-1);
                Bush(P(px,-70+13*Cos(i*4.43f)),45+18*Seed(i+40),Rgb(0x0a1932),Rgb(0x113157),i*7);
            }
            for(int d=-1;d<=1;d+=2)
            {
                for(int i=0;i<3;i++)
                {
                    float px=d*(160+i*57),w=17+13*i;
                    var hue=i==0?Rgb(0x10284a):Rgb(0x07142e);
                    var a=P(px,-120);var b=P(px+d*18,175);var c=P(px-d*56,y);
                    Quad(a-P(w,0),a+P(w,0),b+P(w*.72f,0),b-P(w*.72f,0),hue,hue);
                    Quad(b-P(w*.72f,0),b+P(w*.72f,0),c+P(w,0),c-P(w,0),hue,hue);
                    Tri(b-P(0,65),P(px-d*52,214+i*31),b+P(0,34),hue);
                }
                for(int j=0;j<5;j++)Bush(P(d*(258-j*34),120-j*51),77-j*6,Rgb(0x081535),Rgb(0x113454),j*20);
                for(int i=0;i<5;i++)Bush(P(d*(267-i*39),90-i*47),69-i*6,Ink,Rgb(0x0c2142),i*37);
                for(int i=0;i<9;i++)
                {
                    var pt=P(d*(265-34*i),351+i*16+20*Sin(i*7+d));
                    Bush(pt,98,Ink,Rgb(0x081938),i*23);
                    for(int j=0;j<5;j++)Leaf(pt+P(0,-48),70+34*Seed(i*19+j),-1.57f+(j-2)*.43f,
                        Rgb(0x091631),Rgb(0x060d25));
                }
            }
            Band(x,-y,-94,Ink,Rgb(0x060a20));
            Band(x,-94,-30,Rgb(0x060a20),Rgb(0x060a20,0));
            Light(P(0,-137),337,78,Rgb(0x375788),.42f);
            for(int i=0;i<47;i++)
            {
                float px=(Seed(i+12)-.5f)*x*2;
                var pt=P(px,-100-163*Seed(i+52));
                Dot(pt,4+Seed(i+2)*14,1+Seed(i+1)*2,Rgb(0x142b50,.27f),.09f*Sin(i),8);
            }
            for(int i=0;i<14;i++)
                Bush(P((Seed(i)*2-1)*x,-370+43*Sin(i*9)),108,Ink,Rgb(0x0b1b37),i*95);
        }
        void Signs()
        {
            float t=time;
            Position(id,t,out var center,out float size,out float visibility);
            for(int i=0;i<19;i++)
            {
                float x=(i%2==0?1:-1)*(125+125*Seed(i)+9*Sin(t*1.45f+i));
                var p=P(x,Seed(i+6)*532-269+19*Sin(t+i));
                float f=(.45f+.42f*Cos(t*3+i*12))*Ramp(127,212,Abs(x));
                Light(p,10,10,Aqua,f*.56f);Dot(p,1.3f,1.3f,Alpha(Aqua,f),0,7);
            }
            switch(id)
            {
                case "anuik":ForestEyes(t,center,size);break;
                case "kazuru":SunWheels(t,center,size);break;
                case "popow":Embers(t,center,size);break;
                case "bugaloo":Moon(t,center,size);break;
                case "sepora":Storm(t,center,size);break;
                case "tauris":Jaws(t,center,size);break;
            }
            float darkness=1-Ramp(.03f,.43f,t);
            if(darkness>0)Band(1100,-1600,1600,Alpha(Ink,darkness),Alpha(Ink,darkness));
        }
        void Eye(Vector2 center,float rx,float ry,float open,Color tint,float angle=0)
        {
            if(open<=.001f)return;
            Light(center,rx*4.5f,rx*3.9f,tint,open*.63f);
            Oval(center,rx,ry*open,Rgb(0xfffddd),tint,angle);
            Dot(center+P(0,ry*.08f),rx*.62f,ry*.70f*open,Rgb(0xfffcdc,.83f),angle);
        }
        void ForestEyes(float t,Vector2 p,float h)
        {
            for(int d=-1;d<=1;d+=2)
            {
                Bush(P(d*165,-115+5*Sin(t*5)),111,Ink,Rgb(0x102846),d+93);
                for(int i=0;i<18;i++)
                {
                    float x=(25+i*11)*d;
                    float wave=.17f*Sin(4*t+i)+.68f*Pulse(t,.37f,.18f);
                    Leaf(P(x,-146-14*Sin(i*7)),67+Seed(i)*38,PI*.5f-d*(wave+.4f),Rgb(0x0b2142),Rgb(0x071631));
                }
            }
            Bush(P(0,-183),136,Ink,Rgb(0x0b1c3a),3);
            float wink=Ramp(.52f,.8f,t)*(1-.98f*Pulse(t,1.112f,.066f));
            for(int d=-1;d<=1;d+=2)
            {
                Eye(p+P(d*.101f,.061f)*h,h*.048f,h*.056f,wink,Gold);
                for(int i=0;i<4;i++)
                {
                    float x=d*(i==0?158:i==1?216:i==2?108:181);
                    float y=(i==0?16:i==1?101:i==2?-151:-72)+d*19;
                    float start=1.22f+i*.183f+(d+1)*.047f;
                    float open=Ramp(start,start+.18f,t);
                    float r=4+Seed(i+d*19)*3;
                    for(int k=-1;k<=1;k+=2)
                        Eye(P(x+2.55f*k*r,y+2*Sin(i+t*4)+d*k*2),r,r*.91f,open,i%2==0?Aqua:Rgb(0xffab6d));
                }
            }
        }
        void Arc(Vector2 p,float w,float bend,float thick,Color tint,float slope=0)
        {
            Vector2 a=Vector2.zero;
            for(int j=0;j<=22;j++)
            {
                float q=j/11f-1;
                var b=p+P(w*q,bend*(1-q*q)+slope*q);
                if(j>0)Line(a,b,thick*(.18f+.84f*Sin(PI*(j-.5f)/22)),tint);
                a=b;
            }
        }
        void Ring(Vector2 p,float r,float turn,float power)
        {
            Light(p,r*1.75f,r*1.8f,Rgb(0xff8a14),.42f*power);
            var a=Polar(turn);var tint=Rgb(0xff810b,power);
            for(int j=1;j<=56;j++)
            {
                var b=Polar(turn+2*PI*j/56);
                Quad(p+a*(r-6),p+b*(r-6),p+b*(r+2),p+a*(r+2),tint,Alpha(Gold,power));
                Quad(p+a*(r-4),p+b*(r-4),p+b*r,p+a*r,Alpha(Gold,power),Rgb(0xfff4af,power));
                if(j%14==0)
                {
                    var tip=p+b*(r-2);
                    Dot(tip,5.4f,5.4f,Rgb(0xff8d29,power));
                    Dot(tip,3.5f,3.5f,Rgb(0xffffe3,power));
                }
                a=b;
            }
        }
        void SunWheels(float t,Vector2 p,float h)
        {
            for(int d=-1;d<=1;d+=2)
            {
                float u=Clamp01((t-(d==1?.38f:.1f))/1.10f);
                float lift=Ramp(1.71f,2.24f,t);
                float r=41+8*lift;
                float x=d*(123+205*(1-u)*(1-u)+15*lift);
                float y=-157+r+lift*77+5*Sin(t*5)*lift;
                Light(P(x,-157),58,8,Gold,(1-lift)*.46f);
                Ring(P(x,y),r,-x/r+d*2*lift,1);
                for(int i=0;i<6;i++)
                {
                    float q=Repeat(4*t+i*.17f,1);
                    Star(P(x+q*d*46,-155+25*q*(1-q)*3),4*(1-q)*(1-lift),Gold);
                }
                var eye=p+P(.111f*d,.012f)*h;
                float a=Ramp(1.24f,1.56f,t);
                Light(eye,47,35,Gold,.78f*a);
                Arc(eye,17,14*a,5,Alpha(Gold,a),d*4);
                Arc(eye,16,14*a,2,Rgb(0xfffbe2,a),d*4);
                Dot(eye+P(7*d,-1),4,4,Alpha(Gold,a));
            }
            float k=Ramp(1.59f,1.9f,t);
            Ring(p+P(0,h*.036f),13,0,k);
            Star(p+P(0,h*.036f+24),9*k,Gold);
        }
        void Fire(Vector2 p,float width,float height,float phase,Color low,Color high)
        {
            Vector2 a=Vector2.zero,b=Vector2.zero;
            for(int i=0;i<=24;i++)
            {
                float u=i/24f;
                float w=width*Sqrt(Max(0,Sin(PI*Pow(u,.63f))))*(1-.68f*u);
                var m=p+P(width*(.33f*Sin(phase+5*u)*u+.13f*Sin(phase*1.74f-9*u)*u),height*u);
                var left=m-P(w,0);var right=m+P(w,0);
                if(i>0)Quad(a,b,right,left,Color.Lerp(low,high,u-1f/24),Color.Lerp(low,high,u));
                a=left;b=right;
            }
        }
        void Embers(float t,Vector2 p,float h)
        {
            float power=Ramp(.10f,.69f,t),rush=Ramp(.64f,1.42f,t);
            float light=power*(1-Ramp(1.32f,1.79f,t));
            Vector2 coals=P(0,-148);
            Light(coals,243,31,Rgb(0xfe5915),power*.86f);
            Light(P(0,-62),206,250,Rgb(0xff4314),light);
            if(light>.001f)
            {
                for(int i=-1;i<=1;i++)
                {
                    float m=i==0?1:.62f;
                    var basePoint=coals+P(i*41*rush,0);
                    float s=(41+235*rush+12*Sin(15*t+i))*light*m;
                    Fire(basePoint,(16+76*rush)*light*m,s,10*t+i*9,Rgb(0xffb420),Rgb(0xf32310));
                    Fire(basePoint,(10+55*rush)*light*m,s*.70f,10*t+i*9,Rgb(0xfffbd2),Rgb(0xffd829));
                }
            }
            for(int i=0;i<23;i++)
            {
                float u=Repeat(t*.81f+Seed(i),1);
                var v=coals+P((Seed(41+i)-.5f)*u*342+u*32*Sin(7*t+i),u*366);
                float r=power*Sin(PI*u)*(1+3*Seed(i+225));
                Light(v,5*r,5*r,Gold,r*.19f);Dot(v,r,r*1.9f,Gold,Sin(i+t)*.66f,10);
            }
            float sizzle=Ramp(1.42f,1.76f,t);
            for(int d=-1;d<=1;d+=2)
            {
                var eye=p+P(.086f*d,.077f)*h;
                Light(eye,55,39,Rgb(0xff4814),sizzle);
                var c=Rgb(0xffdf3b,sizzle);
                Tri(eye+P(-19*d,-4),eye+P(21*d,26),eye+P(12*d,-17),c);
                Line(eye+P(-19*d,-4),eye+P(21*d,26),2,Rgb(0xfff5bf,sizzle));
            }
        }
        void Moon(float t,Vector2 p,float h)
        {
            float u=Ramp(.16f,1.15f,t),v=Ramp(1.04f,1.79f,t);
            var moon=Vector2.Lerp(P(0,205),p-P(0,h*.23f),v);
            float r=Lerp(52,22,v);
            Light(moon,3*r,3*r,Aqua,u);
            Dot(moon,r,r,Alpha(Gold,u),0,54);
            if(u>0)Dot(moon+P(r*(2.15f-u*1.75f),r*.22f),r*.92f,r*.92f,Alpha(Ink,u),0,54);
            for(int i=0;i<8;i++)
            {
                var pos=moon+Polar(t*1.4f+i*.7854f)*(r*1.4f+27);
                Star(pos,(6+2*Sin(t*6+i))*u,Alpha(Gold,u));
            }
            for(int d=-1;d<=1;d+=2)
            {
                var eye=p+P(d*.093f,.059f)*h;
                float a=Ramp(1.07f,1.44f,t);
                Light(eye,39,32,Aqua,.78f*a);
                Arc(eye,20,-11,4,Rgb(0xc7fffa,a));
            }
        }
        void Bolt(Vector2 a,Vector2 b,int seed,float power)
        {
            var before=a;
            for(int j=1;j<=12;j++)
            {
                var after=Vector2.Lerp(a,b,j/12f);
                if(j!=12)after+=P((Seed(j+seed)-.5f)*45,(Seed(j+seed+14)-.5f)*24);
                Line(before,after,6,Rgb(0xbd65ff,power*.42f));
                Line(before,after,1.9f,Rgb(0xe1defe,power));
                if(j==6||j==9)Line(after,after+P(41*Sin(seed+j),-37),1,Rgb(0xe9d6ff,power));
                before=after;
            }
        }
        void Storm(float t,Vector2 p,float h)
        {
            float strike=Pulse(t,.85f,.14f),echo=Pulse(t,1.55f,.19f);
            float u=Ramp(.76f,1.02f,t);
            var gem=p+P(0,.32f*h);
            Light(gem,147,120,Rgb(0xb26dff),strike*.72f+echo*.48f);
            Bolt(P(-145,387),gem,7,strike);
            for(int d=-1;d<=1;d+=2)
            {
                Bolt(gem,P(226*d,-74),50+d,echo);
                var eye=p+P(.086f*d,.111f)*h;
                Eye(eye,24,12,u,Gold,d*.68f);
                Dot(eye,3,10*u,Alpha(Ink,u));
            }
            Dot(gem,14*u,23*u,Rgb(0xffd9fe,u));
            Star(gem,32*echo,Color.white);
        }
        void Jaws(float t,Vector2 p,float h)
        {
            float u=Ramp(.41f,.79f,t),chomp=Pulse(t,1.31f,.153f);
            for(int d=-1;d<=1;d+=2)
            {
                var eye=p+P(.113f*d,.188f)*h;
                Eye(eye,.084f*h,.032f*h,u,Rgb(0x95e9ff),d*.71f);
            }
            var grin=p+P(0,.092f*h);float grow=Ramp(.83f,1.17f,t);
            Light(grin,h*.34f,h*.173f,Aqua,grow*.26f);
            for(int i=0;i<9;i++)
            {
                float a=(i-4)/4.5f,x=a*.178f*h;
                float rise=(a*a-.5f)*.061f*h;
                float size=grow*h*.019f;
                var v=grin+P(x,rise);
                for(int d=-1;d<=1;d+=2)
                {
                    var m=v+P(d*size*.43f,d*(size*1.34f+chomp*h*.059f));
                    Tri(m+P(-size,0),m+P(size,0),m-P(0,d*size*1.86f),Rgb(0xe4fafc));
                }
            }
            for(int i=0;i<11;i++)
            {
                float k=Ramp(1.45f,1.98f,t);
                var q=grin+Polar(i*.5712f)*Lerp(72,218,k);
                Star(q,Sin(k*PI)*9,Aqua);
            }
        }
    }
}
#endif
