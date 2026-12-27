using MonsterPouch.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // A quiet emblem. Each feather and its chime share the loading screen's unscaled clock.
    public sealed class FafoStudioIntro : MonoBehaviour
    {
        public const string AtlasPath = "MonsterPouch/UI/Branding/Fafo/fafo-peacock-outlined-atlas-v5";
        public const string ShaderPath = "MonsterPouch/UI/Branding/Fafo/FafoColorReveal";
        public const string TailPath = AtlasPath;
        public const string TailShaderPath = "MonsterPouch/UI/Branding/Fafo/FafoTailReveal";
        public const string ChimePath = "MonsterPouch/UI/Branding/Fafo/fafo-feather-chime";
        public const float ColorCompleteSeconds = 3f;
        public const float FullColorHoldSeconds = 1f;
        public const float FadeSeconds = .35f;
        public const float FadeStartSeconds = ColorCompleteSeconds + FullColorHoldSeconds;
        public const float Duration = FadeStartSeconds + FadeSeconds;
        static readonly float[] Starts = { .20f, .78f, 1.22f, 1.55f, 1.80f, 1.99f, 2.13f };
        static readonly int[] Notes = { 0, 2, 4, 7, 9, 11, 12 };
        readonly Image[] feathers = new Image[7];
        readonly Material[] featherMaterials = new Material[7];
        Image body;
        CanvasGroup group;
        FafoSoftGlow halo;
        Sprite bodySprite, featherSprite;
        Material silhouette;
        AudioSource chime;
        Outline bodySeparation;
        public int PresentedFeathers { get; private set; }

        public static FafoStudioIntro Create(Transform parent)
        {
            var atlas = Resources.Load<Texture2D>(AtlasPath);
            var shader = Resources.Load<Shader>(ShaderPath);
            var fan = Resources.Load<Texture2D>(TailPath);
            var tailShader = Resources.Load<Shader>(TailShaderPath);
            if (atlas == null || shader == null || fan == null || tailShader == null) { Debug.LogError("Fafo emblem, tail or shader is missing."); return null; }
            var root = new GameObject("Fafo studio emblem",typeof(RectTransform),typeof(CanvasGroup));
            root.transform.SetParent(parent,false);
            var rect=(RectTransform)root.transform;rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;
            rect.offsetMin=rect.offsetMax=Vector2.zero;
            var intro=root.AddComponent<FafoStudioIntro>();intro.group=root.GetComponent<CanvasGroup>();
            intro.group.blocksRaycasts=false;intro.group.interactable=false;
            var backdrop=ImageUnder(root.transform,"Fafo dark backdrop");backdrop.color=new Color32(9,15,23,255);
            backdrop.rectTransform.anchorMin=Vector2.zero;backdrop.rectTransform.anchorMax=Vector2.one;
            backdrop.rectTransform.offsetMin=backdrop.rectTransform.offsetMax=Vector2.zero;
            // Fade the emblem onto its own dark screen, never onto the next artwork.
            var backdropGroup=backdrop.gameObject.AddComponent<CanvasGroup>();
            backdropGroup.ignoreParentGroups=true;backdropGroup.blocksRaycasts=false;backdropGroup.interactable=false;
            var glow=new GameObject("Fafo soft light",typeof(RectTransform),typeof(CanvasRenderer),typeof(FafoSoftGlow));
            glow.transform.SetParent(root.transform,false);intro.halo=glow.GetComponent<FafoSoftGlow>();intro.halo.raycastTarget=false;
            intro.halo.rectTransform.anchorMin=intro.halo.rectTransform.anchorMax=Vector2.zero;
            float half=atlas.width*.5f;
            intro.bodySprite=Sprite.Create(atlas,new Rect(0,0,half,atlas.height),new Vector2(.5f,.15f),100,0,SpriteMeshType.FullRect);
            intro.featherSprite=Sprite.Create(fan,new Rect(half,0,half,fan.height),new Vector2(.495f,.1725f),100,0,SpriteMeshType.FullRect);
            intro.silhouette=new Material(shader){name="Fafo smooth silhouette",hideFlags=HideFlags.DontSave};
            for(int i=0;i<7;i++)
            {
                var feather=ImageUnder(root.transform,"Fafo feather "+i,i);feather.sprite=intro.featherSprite;
                // Each view uses its own contour mesh on the shared atlas.
                var material=new Material(tailShader){name="Fafo feather material "+i,hideFlags=HideFlags.DontSave};
                intro.featherMaterials[i]=material;feather.material=material;ConfigurePart(feather);
                feather.rectTransform.pivot=new Vector2(.495f,.1725f);
                intro.feathers[i]=feather;
            }
            intro.body=ImageUnder(root.transform,"Fafo slender body");intro.body.sprite=intro.bodySprite;
            intro.body.material=intro.silhouette;ConfigurePart(intro.body);
            intro.bodySeparation=intro.body.gameObject.AddComponent<Outline>();
            intro.bodySeparation.effectColor=new Color32(9,15,23,255);
            intro.chime=root.AddComponent<AudioSource>();intro.chime.playOnAwake=false;intro.chime.loop=false;
            intro.chime.spatialBlend=0;intro.chime.priority=80;intro.chime.clip=Resources.Load<AudioClip>(ChimePath);
            intro.Layout(new Vector2(Screen.width,Screen.height),Screen.safeArea);intro.Present(0);
            return intro;
        }
        static Image ImageUnder(Transform parent,string name,int featherIndex=-1)
        {
            var child=new GameObject(name,typeof(RectTransform),typeof(CanvasRenderer),featherIndex<0?typeof(Image):typeof(FafoFeatherImage));child.transform.SetParent(parent,false);
            var image=child.GetComponent<Image>();image.raycastTarget=false;
            if(image is FafoFeatherImage feather)feather.Configure(featherIndex);
            return image;
        }
        static void ConfigurePart(Image image)
        {
            image.rectTransform.anchorMin=image.rectTransform.anchorMax=Vector2.zero;
            image.rectTransform.pivot=new Vector2(.5f,.15f);image.preserveAspect=true;
        }
        public void Layout(Vector2 screen,Rect safeArea)
        {
            Rect safe=PortraitViewport.NormalizeSafeArea(screen,safeArea);float unit=Mathf.Min(safe.width,safe.height)/540;
            var origin=new Vector2(safe.center.x,safe.yMin+safe.height*.41f);
            float aspect=featherSprite.rect.width/featherSprite.rect.height;
            foreach(var feather in feathers){feather.rectTransform.sizeDelta=new Vector2(430,430/aspect)*unit;feather.rectTransform.anchoredPosition=origin;}
            body.rectTransform.sizeDelta=Vector2.one*320*unit;body.rectTransform.anchoredPosition=origin-Vector2.up*14*unit;
            bodySeparation.effectDistance=new Vector2(1.5f,-1.5f)*unit;
            halo.rectTransform.sizeDelta=Vector2.one*410*unit;halo.rectTransform.anchoredPosition=origin+Vector2.up*80*unit;
        }
        public void Present(float age)
        {
            if(group==null)return;
            if(age>=Duration){group.alpha=0;gameObject.SetActive(false);return;}
            float color=Smooth((age-2.45f)/.55f),visible=0;
            group.alpha=1-Smooth((age-FadeStartSeconds)/FadeSeconds);
            for(int i=0;i<7;i++)
            {
                float opacity=Smooth((age-Starts[i])/.12f);visible+=opacity;
                feathers[i].color=new Color(1,1,1,opacity);
                featherMaterials[i].SetFloat("_Reveal",color);
                featherMaterials[i].SetFloat("_Softness",1.25f*(1-opacity));
                ((FafoFeatherImage)feathers[i]).AppearanceSoftness=1.25f*(1-opacity);
            }
            body.color=new Color(1,1,1,Smooth(age/.22f));
            silhouette.SetFloat("_Reveal",color);
            bodySeparation.effectColor=new Color(9f/255,15f/255,23f/255,1-color);
            halo.color=new Color(220f/255,246f/255,1,.015f+visible/7*.16f);
            while(PresentedFeathers<7 && age>=Starts[PresentedFeathers])
            {
                int index=PresentedFeathers++;
                float volume=Mathf.Clamp01(PlayerPrefs.GetFloat("monster-pouch.volume",.65f));
                if(chime!=null && chime.clip!=null && volume>0)
                {
                    chime.pitch=Mathf.Pow(2,Notes[index]/12f);chime.volume=volume*.42f;chime.Play();
                }
            }
        }
        static float Smooth(float value)=>Mathf.SmoothStep(0,1,Mathf.Clamp01(value));
        void OnDisable(){if(chime!=null)chime.Stop();}
        void OnApplicationPause(bool paused){if(paused && chime!=null)chime.Stop();}
        void OnDestroy()
        {
            if(silhouette!=null)Destroy(silhouette);
            foreach(var material in featherMaterials)if(material!=null)Destroy(material);
            if(bodySprite!=null)Destroy(bodySprite);
            if(featherSprite!=null)Destroy(featherSprite);
        }
    }

    // Soft radial light without post-processing, bloom, extra textures or full-screen blur.
    public sealed class FafoSoftGlow : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();var rect=rectTransform.rect;const int segments=48;
            mesh.AddVert(rect.center,color,Vector2.zero);
            for(int ring=0;ring<4;ring++)
            {
                float radius=(ring+1)*.25f;var tint=color;
                tint.a*=ring==0?.64f:ring==1?.30f:ring==2?.07f:0f;
                for(int i=0;i<segments;i++)
                {
                    float a=i*Mathf.PI*2/segments;
                    mesh.AddVert(rect.center+new Vector2(Mathf.Cos(a)*rect.width*.5f,Mathf.Sin(a)*rect.height*.5f)*radius,tint,Vector2.zero);
                }
            }
            for(int i=0;i<segments;i++)
            {
                int next=(i+1)%segments;mesh.AddTriangle(0,1+i,1+next);
                for(int ring=0;ring<3;ring++)
                {
                    int a=1+ring*segments+i,b=1+ring*segments+next;
                    mesh.AddTriangle(a,a+segments,b);mesh.AddTriangle(b,a+segments,b+segments);
                }
            }
        }
    }
}
