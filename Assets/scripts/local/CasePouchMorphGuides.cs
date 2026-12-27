using UnityEngine;
namespace MonsterPouch.Local
{
    // Four opening silhouettes measured from the approved atlases. Only the open,
    // unlit cell supplies pixels: inconsistent teeth/patterns never crossfade.
    // Texture pixels, import settings and registration offsets remain unchanged.
    public static class CasePouchMorphGuides
    {
        public const int Columns = 20, Rows = 15;
        public const int CanonicalPose = 2;
        // The inner mouth lies between the two rigid tooth bands (rows 7..9).
        // Values outside [0,1] keep the procedural light off lips/face/body.
        public static float MouthCoordinate(int row)
        {
            if(row<=6)return -1;if(row==7)return 0;if(row==8)return .5f;
            return row==9?1:2;
        }
        static readonly float[] X = {0,.06f,.10f,.13f,.16f,.20f,.25f,.32f,.39f,.47f,.55f,.63f,.70f,.76f,.80f,.84f,.90f,.94f,.97f,1};
        static readonly float[] MouthX = {.16f,.23f,.34f,.5f,.65f,.76f};
        static readonly float[] blue = { 0.1244019f, 0.8692185f, 0.5748048f, 0.5768718f, 0.5770879f, 0.5773752f, 0.5750546f, 0.5695312f, 0.6100552f, 0.6156576f, 0.6204970f, 0.6179041f, 0.6148558f, 0.6073368f, 0.1244019f, 0.8692185f, 0.5619484f, 0.5503434f, 0.5493295f, 0.5578629f, 0.5639550f, 0.5596963f, 0.6068508f, 0.6189289f, 0.6243069f, 0.6270308f, 0.6224293f, 0.6101592f, 0.0861244f, 0.8755981f, 0.5189002f, 0.4831020f, 0.4827311f, 0.5000900f, 0.5167401f, 0.5140440f, 0.5956053f, 0.6528175f, 0.6816171f, 0.6951793f, 0.6741526f, 0.6363661f, 0.0877193f, 0.8787879f, 0.5190950f, 0.4877718f, 0.4868197f, 0.5006929f, 0.5212252f, 0.5177259f, 0.6550133f, 0.7006628f, 0.7415830f, 0.7658473f, 0.7332326f, 0.6609681f };
        static readonly float[] naturalis = { 0.1148325f, 0.8708134f, 0.5665777f, 0.5672924f, 0.5689568f, 0.5685992f, 0.5676548f, 0.5621100f, 0.6040369f, 0.6074739f, 0.6116208f, 0.6101128f, 0.6077962f, 0.6008477f, 0.1148325f, 0.8708134f, 0.5578012f, 0.5445376f, 0.5441686f, 0.5512620f, 0.5555388f, 0.5512420f, 0.6051796f, 0.6157443f, 0.6201397f, 0.6223268f, 0.6165898f, 0.6039396f, 0.0765550f, 0.8740032f, 0.5183043f, 0.4823015f, 0.4821054f, 0.5010232f, 0.5172796f, 0.5123054f, 0.5948720f, 0.6555013f, 0.6867950f, 0.6987258f, 0.6772967f, 0.6379131f, 0.0781499f, 0.8740032f, 0.5168870f, 0.4837932f, 0.4838858f, 0.4998085f, 0.5192837f, 0.5144322f, 0.6347964f, 0.6985646f, 0.7304901f, 0.7607656f, 0.7304625f, 0.6411038f };
        static readonly float[] aquarion = { 0.1244019f, 0.8660287f, 0.5751457f, 0.5755498f, 0.5760989f, 0.5766526f, 0.5737811f, 0.5678335f, 0.6090974f, 0.6134779f, 0.6183189f, 0.6161582f, 0.6141399f, 0.6073251f, 0.1228070f, 0.8660287f, 0.5595492f, 0.5473223f, 0.5468542f, 0.5550396f, 0.5625112f, 0.5595203f, 0.6100183f, 0.6228090f, 0.6297298f, 0.6318726f, 0.6255938f, 0.6116844f, 0.0845295f, 0.8724083f, 0.5155545f, 0.4784016f, 0.4774512f, 0.4965795f, 0.5144079f, 0.5122171f, 0.5949519f, 0.6540920f, 0.6891462f, 0.6981909f, 0.6749599f, 0.6331716f, 0.0845295f, 0.8724083f, 0.5182164f, 0.4833851f, 0.4810966f, 0.4986416f, 0.5172623f, 0.5145183f, 0.6527069f, 0.6977062f, 0.7393167f, 0.7615310f, 0.7281338f, 0.6601503f };
        static readonly float[] geothar = { 0.1180223f, 0.8724083f, 0.5595905f, 0.5607345f, 0.5608238f, 0.5605922f, 0.5576584f, 0.5528196f, 0.5906788f, 0.5975760f, 0.6019176f, 0.5999235f, 0.5981143f, 0.5899222f, 0.1180223f, 0.8724083f, 0.5403772f, 0.5269182f, 0.5260569f, 0.5332515f, 0.5400352f, 0.5354714f, 0.5883582f, 0.6025538f, 0.6091559f, 0.6120319f, 0.6067507f, 0.5939000f, 0.0781499f, 0.8787879f, 0.5113954f, 0.4768280f, 0.4767308f, 0.4927105f, 0.5082304f, 0.5052187f, 0.5960059f, 0.6529218f, 0.6885238f, 0.6990823f, 0.6780574f, 0.6344583f, 0.0797448f, 0.8787879f, 0.5097214f, 0.4774782f, 0.4788305f, 0.4937285f, 0.5117725f, 0.5079881f, 0.6507808f, 0.6945239f, 0.7392590f, 0.7627804f, 0.7294432f, 0.6590305f };
        static readonly float[] volkanar = { 0.1228070f, 0.8755981f, 0.5613303f, 0.5641715f, 0.5649304f, 0.5653667f, 0.5619974f, 0.5562250f, 0.5987585f, 0.6032312f, 0.6080195f, 0.6052530f, 0.6013233f, 0.5943994f, 0.1228070f, 0.8755981f, 0.5500532f, 0.5379455f, 0.5375338f, 0.5449070f, 0.5512711f, 0.5464555f, 0.5973253f, 0.6108767f, 0.6158260f, 0.6174855f, 0.6094598f, 0.5984953f, 0.1228070f, 0.9170654f, 0.5574725f, 0.5222215f, 0.5224146f, 0.5397587f, 0.5539306f, 0.5488610f, 0.6367628f, 0.6906401f, 0.7278235f, 0.7338953f, 0.7125824f, 0.6748976f, 0.1228070f, 0.9170654f, 0.5569253f, 0.5242816f, 0.5245638f, 0.5409056f, 0.5546534f, 0.5504837f, 0.6910819f, 0.7341060f, 0.7728079f, 0.7891711f, 0.7627523f, 0.6992642f };
        static readonly float[] aireola = { 0.1148325f, 0.8724083f, 0.5516263f, 0.5510773f, 0.5527099f, 0.5534746f, 0.5506571f, 0.5464717f, 0.5884972f, 0.5943435f, 0.5981904f, 0.5951253f, 0.5931267f, 0.5876283f, 0.1148325f, 0.8724083f, 0.5433726f, 0.5262788f, 0.5234605f, 0.5282197f, 0.5331664f, 0.5337364f, 0.5882356f, 0.6004345f, 0.6036223f, 0.6043804f, 0.5992393f, 0.5890337f, 0.0781499f, 0.8724083f, 0.5052033f, 0.4689270f, 0.4683313f, 0.4826270f, 0.4971305f, 0.4937275f, 0.5826824f, 0.6342279f, 0.6676937f, 0.6803057f, 0.6594130f, 0.6100551f, 0.0781499f, 0.8724083f, 0.5041619f, 0.4688033f, 0.4689100f, 0.4821259f, 0.4974765f, 0.4947340f, 0.6249990f, 0.6740244f, 0.7366678f, 0.7264697f, 0.7202764f, 0.6368570f };
        static readonly float[] royal = { 0.1212121f, 0.8995215f, 0.5518341f, 0.5518341f, 0.5518341f, 0.5518341f, 0.5518341f, 0.5518341f, 0.5837321f, 0.5837321f, 0.5837321f, 0.5837321f, 0.5837321f, 0.5837321f, 0.1212121f, 0.8995215f, 0.5472754f, 0.5353515f, 0.5325930f, 0.5390110f, 0.5378343f, 0.5372654f, 0.5898904f, 0.6051967f, 0.6142489f, 0.6191539f, 0.6098185f, 0.5928609f, 0.1212121f, 0.8995215f, 0.5532662f, 0.5288429f, 0.5271610f, 0.5385971f, 0.5429765f, 0.5411042f, 0.6295875f, 0.6892297f, 0.7205573f, 0.7327630f, 0.7114376f, 0.6673867f, 0.1212121f, 0.8995215f, 0.5527838f, 0.5281981f, 0.5261500f, 0.5363901f, 0.5416484f, 0.5415430f, 0.6965141f, 0.7219219f, 0.7637452f, 0.8022329f, 0.7497209f, 0.6827053f };
        static float[] Guide(string key)
        {
            switch(key)
            {
                case "naturalis":return naturalis;case "aquarion":return aquarion;
                case "geothar":return geothar;case "volkanar":return volkanar;
                case "aireola":return aireola;case "royal":return royal;default:return blue;
            }
        }
        static float Curve(float[] values,int start,float x)
        {
            for(int i=1;i<MouthX.Length;i++)
                if(x<=MouthX[i])return Mathf.Lerp(values[start+i-1],values[start+i],Mathf.InverseLerp(MouthX[i-1],MouthX[i],x));
            return values[start+MouthX.Length-1];
        }
        public static Vector2 Point(string key,int pose,int column,int row)
        {
            pose=Mathf.Clamp(pose,0,3);column=Mathf.Clamp(column,0,Columns-1);row=Mathf.Clamp(row,0,Rows-1);
            var guide=Guide(key);int start=pose*14;
            // Landmarks are in a shared registered space. Cancel each source
            // drawing's export drift in its UVs as well as its mesh position;
            // otherwise a centre-correct silhouette would still double its eyes.
            float drift=CasePouchPoseRegistration.Offset(key,pose).x;
            float x=column==0?0:column==Columns-1?1:Mathf.Clamp01(X[column]-drift);
            float top=guide[start],floor=guide[start+1];
            float upper=Curve(guide,start+2,x),lower=Curve(guide,start+8,x);
            // The pull-tab stays a small rigid part of the original image. The
            // mouth deformation falls away before it; no extra zipper is drawn.
            float side=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.78f,.86f,x));
            lower=Mathf.Lerp(lower,upper+.11f,side);
            // Keep the two tooth/lip bands thick even when the dark cavity
            // closes. The narrow interior absorbs the compression first.
            float half=Mathf.Min(.017f,(lower-upper)*.46f);
            float value;
            switch(row)
            {
                case 0:value=0;break;
                case 1:value=top;break;
                case 2:value=top+.07f;break;
                case 3:value=top+.16f;break;
                case 4:value=Mathf.Min(top+.29f,upper-.07f);break;
                case 5:value=upper-.04f;break;
                case 6:value=upper-half;break;
                case 7:value=upper+half;break;
                case 8:value=(upper+lower)*.5f;break;
                case 9:value=lower-half;break;
                case 10:value=lower+half;break;
                case 11:value=Mathf.Min(lower+.043f,floor-.025f);break;
                case 12:value=Mathf.Lerp(Mathf.Min(lower+.043f,floor-.025f),floor,.55f);break;
                case 13:value=floor;break;
                default:value=1;break;
            }
            return new Vector2(x,Mathf.Clamp01(value));
        }
    }
}
