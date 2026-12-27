float _SharedEnrage,_SharedGuard,_SharedScale,_SharedMirror;
float _PlacementLight;
float3 SharedHueMix(float3 rgb,float3 hue,float amount)
{
    float peak=max(rgb.r,max(rgb.g,rgb.b));
    // Black has no hue to mix. Keep it exact, including opaque contour texels.
    if(peak<=0)return rgb;
    // Stay above the half normal range and keep reciprocals at most 10000 on mobile.
    const float minimumDenominator=.0001;
    float3 mixed=lerp(rgb,hue*peak,saturate(amount));
    // Preserve the texel's light/shadow value, then match its linear luminance.
    float mixedPeak=max(mixed.r,max(mixed.g,mixed.b));
    mixed*=peak/max(minimumDenominator,mixedPeak);
    float3 weights=float3(.2126,.7152,.0722);
    float before=dot(rgb,weights),after=dot(mixed,weights);
    if(after>before)mixed*=before/max(minimumDenominator,after);
    else mixed=lerp(mixed,float3(peak,peak,peak),saturate((before-after)/max(minimumDenominator,peak-after)));
    return mixed;
}
float3 SharedBattlePalette(float3 rgb)
{
    if(_SharedGuard>0)return SharedHueMix(rgb,float3(1,.67,.055),_SharedGuard);
    if(_SharedMirror>0){
        #ifndef UNITY_COLORSPACE_GAMMA
        rgb=LinearToGammaSpace(rgb);
        #endif
        float lum=dot(rgb,float3(.28,.57,.15));
        float3 shadow=float3(.122,.145,.188),mid=float3(.635,.698,.773),high=float3(.957,.984,1);
        float3 silver=lum<.5?lerp(shadow,mid,lum*2):lerp(mid,high,lum*2-1);
        rgb=lerp(rgb,silver,_SharedMirror*saturate(.28+lum*4.5));
        #ifndef UNITY_COLORSPACE_GAMMA
        rgb=GammaToLinearSpace(rgb);
        #endif
        return rgb;
    }
    if(_SharedEnrage>0)rgb=SharedHueMix(rgb,float3(.20,.025,1),_SharedEnrage);
    if(_SharedScale>0)rgb=SharedHueMix(rgb,float3(1,.67,.055),_SharedScale);
    return rgb;
}
float3 SharedStatusPalette(float3 rgb)
{
    rgb=SharedBattlePalette(rgb);
    if(_PlacementLight<=0)return rgb;
    #ifndef UNITY_COLORSPACE_GAMMA
    rgb=LinearToGammaSpace(rgb);
    #endif
    float value=max(rgb.r,max(rgb.g,rgb.b));
    float fill=.19+.67*smoothstep(.025,.63,value);
    rgb+=(1-saturate(rgb))*float3(1,.80,.35)*fill*_PlacementLight;
    #ifndef UNITY_COLORSPACE_GAMMA
    rgb=GammaToLinearSpace(rgb);
    #endif
    return rgb;
}
