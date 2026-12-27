using UnityEngine;
using UnityEngine.UI;
namespace MonsterPouch.Local
{
    // Lives on an already existing Image. It owns no render surface or combat callback.
    public sealed class OwnAttackFxBinding : MonoBehaviour
    {
        OwnAttackFxRuntime.Lease lease; string key;
        Sprite ownedSprite,nativeSprite;
        Vector2 ownSize,nativeSize;
        Vector3 ownScale,nativeScale;
        Quaternion ownRotation,nativeRotation;
        bool nativePreserve;
        public struct NativePose {public Sprite Sprite;public Vector2 Size;public Vector3 Scale;public Quaternion Rotation;public bool Preserve;}
        public NativePose CaptureNative(Image image)
        {
            bool stillOwn=ownedSprite!=null&&image.sprite==ownedSprite;
            if(!stillOwn)
            {
                nativeSprite=image.sprite;nativeSize=image.rectTransform.sizeDelta;
                nativeScale=image.rectTransform.localScale;nativeRotation=image.rectTransform.localRotation;nativePreserve=image.preserveAspect;
            }
            else
            {
                // A producer may reset geometry but carry the last Sprite to its next sample.
                if(image.rectTransform.sizeDelta!=ownSize)nativeSize=image.rectTransform.sizeDelta;
                if(image.rectTransform.localScale!=ownScale)nativeScale=image.rectTransform.localScale;
                if(image.rectTransform.localRotation!=ownRotation)nativeRotation=image.rectTransform.localRotation;
                if(image.preserveAspect)nativePreserve=true;
            }
            return new NativePose{Sprite=nativeSprite,Size=nativeSize,Scale=nativeScale,Rotation=nativeRotation,Preserve=nativePreserve};
        }
        public void MarkOwn(Image image)
        {ownedSprite=image.sprite;ownSize=image.rectTransform.sizeDelta;ownScale=image.rectTransform.localScale;ownRotation=image.rectTransform.localRotation;}
        public OwnAttackFxRuntime.Lease Resolve(string unit,string action)
        {
            string next=unit+"/"+action;
            if(next==key&&lease!=null)return lease;
            Release();key=next;lease=OwnAttackFxRuntime.Acquire(unit,action);return lease;
        }
        void Release(){lease?.Dispose();lease=null;key=null;}
        void OnDisable()
        {
            var image=GetComponent<Image>();
            if(image!=null&&ownedSprite!=null&&image.sprite==ownedSprite)
            {
                image.sprite=nativeSprite;image.preserveAspect=nativePreserve;
                image.rectTransform.sizeDelta=nativeSize;image.rectTransform.localScale=nativeScale;image.rectTransform.localRotation=nativeRotation;
            }
            ownedSprite=null;Release();
        }
        void OnDestroy(){Release();}
    }
}
