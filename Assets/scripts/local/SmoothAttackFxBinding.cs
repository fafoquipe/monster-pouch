using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // A single existing Image is replaced in place, with complete restoration for pooled owners.
    public sealed class SmoothAttackFxBinding : MonoBehaviour
    {
        public struct Pose
        {
            public Sprite Sprite; public Vector2 Size;public Vector3 Scale;
            public Quaternion Rotation;public Color Color;public bool Preserve;
        }
        Pose native,own;bool owns;
        public Pose Capture(Image image)
        {
            var rect=image.rectTransform;
            if(!owns)
                native=new Pose{Sprite=image.sprite,Size=rect.sizeDelta,Scale=rect.localScale,Rotation=rect.localRotation,Color=image.color,Preserve=image.preserveAspect};
            else
            {
                // A producer may write only sprite/size on the next sample. Never
                // promote the other still-owned animated properties to a new base.
                if(image.sprite!=own.Sprite)native.Sprite=image.sprite;
                if(rect.sizeDelta!=own.Size)native.Size=rect.sizeDelta;
                if(rect.localScale!=own.Scale)native.Scale=rect.localScale;
                if(rect.localRotation!=own.Rotation)native.Rotation=rect.localRotation;
                if(image.color!=own.Color)native.Color=image.color;
                if(image.preserveAspect!=own.Preserve)native.Preserve=image.preserveAspect;
            }
            return native;
        }
        public void Mark(Image image)
        {owns=true;own=new Pose{Sprite=image.sprite,Size=image.rectTransform.sizeDelta,Scale=image.rectTransform.localScale,Rotation=image.rectTransform.localRotation,Color=image.color,Preserve=image.preserveAspect};}
        void OnDisable()
        {
            var image=GetComponent<Image>();
            if(owns&&image!=null&&image.sprite==own.Sprite)
            {
                image.sprite=native.Sprite;image.rectTransform.sizeDelta=native.Size;
                image.rectTransform.localScale=native.Scale;image.rectTransform.localRotation=native.Rotation;
                image.color=native.Color;image.preserveAspect=native.Preserve;
            }
            owns=false;
        }
    }
}
