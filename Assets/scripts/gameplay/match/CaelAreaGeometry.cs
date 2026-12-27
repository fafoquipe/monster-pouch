using System;
namespace MonsterPouch.Gameplay.Match
{
    // Range is measured in offsets (Chebyshev); propagationWidth is a side length.
    // Keeping these domains separate prevents an effect footprint from shrinking acquisition.
    public static class CaelAreaGeometry
    {
        public const string Main="cael-torbellino-de-hojas", Expanded="cael-savia-dorada";
        public static AbilityAreaDefinition Range(AbilityAreaDefinition edited,int range) =>
            edited?.IsEdited==true?edited.Copy():new AbilityAreaDefinition {
                Shape=AbilityAreaShape.Square,SquareSize=(int)Math.Min(int.MaxValue,2L*Math.Max(0,range)+1),IncludeCenter=true };
        public static AbilityAreaDefinition Propagation(AbilityAreaDefinition basic,AbilityAreaDefinition upgrade,
            int width,int extraWidth,bool expanded)
        {
            if(expanded && upgrade?.IsEdited==true)return upgrade.Copy();
            // A purchased upgrade enlarges an authored square. Non-square masks remain explicit.
            if(basic?.IsEdited==true) {
                var result=basic.Copy();
                if(expanded&&result.Shape==AbilityAreaShape.Square&&result.SquareSize>0)
                    result.SquareSize=(int)Math.Min(int.MaxValue,Math.Max(0L,(long)result.SquareSize+extraWidth));
                return result;
            }
            return new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,
                SquareSize=(int)Math.Min(int.MaxValue,Math.Max(0L,(long)width+(expanded?extraWidth:0))),IncludeCenter=true};
        }
    }
}
