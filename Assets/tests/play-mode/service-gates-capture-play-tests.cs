using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using MonsterPouch.Local;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class ServiceGatesCapturePlayTests
{
    sealed class StatusQuery : IServiceStatusQuery
    {
        public ServiceStatusSnapshot Value;
        public bool IsDone=>true; public bool Succeeded=>true;
        public ServiceStatusSnapshot Result=>Value; public void Cancel(){}
    }
    sealed class StatusProvider : IServiceStatusProvider
    {
        public ServiceStatusSnapshot Value;
        public IServiceStatusQuery Query()=>new StatusQuery{Value=Value};
    }
    sealed class UpdateQuery : IPlayUpdateQuery
    {
        public PlayUpdateAvailability Value;
        public bool IsDone=>true;public bool Succeeded=>true;
        public PlayUpdateAvailability Availability=>Value;public bool ImmediateAllowed=>true;public object Ticket=>this;
    }
    sealed class UpdateProvider : IPlayUpdateProvider
    {
        public PlayUpdateAvailability Value=PlayUpdateAvailability.Current;
        public IPlayUpdateQuery Query()=>new UpdateQuery{Value=Value};
        public IPlayUpdateFlow StartImmediate(object ticket){Assert.Fail("Capture must not open native Play");return null;}
    }
    [UnityTest] public IEnumerator CaptureDrainMaintenanceAndRequiredUpdate()
    {
        bool spanish=GameText.Spanish;GameText.SetLanguage(true);
        bool hadEvents=EventSystem.current!=null;GameObject ownedEvents=null;
        try
        {
            foreach(var size in new[]{new Vector2Int(540,960),new Vector2Int(1080,2400)})
            {
                var view=new InteractionCaptureGameView();GameObject host=null;
                try
                {
                    yield return view.Open(size.x,size.y);
                    host=new GameObject("Service capture isolated");
                    var play=host.AddComponent<PlayUpdateGate>();play.SetPreflightBlocked(true);
                    var updates=new UpdateProvider();play.Initialize(updates,true);
                    var status=new StatusProvider{Value=Snapshot("draining",1)};
                    var service=host.AddComponent<ServiceStatusGate>();service.Initialize(status,true,play,3);
                    if(!hadEvents&&EventSystem.current!=null)ownedEvents=EventSystem.current.gameObject;
                    yield return Settle();Assert.False(service.Blocking);Assert.False(service.CanEnter);
                    yield return Capture("aviso",size);
                    status.Value=Snapshot("maintenance",2);service.Retry();
                    yield return Settle();Assert.True(service.Blocking);
                    yield return Capture("mantenimiento",size);
                    updates.Value=PlayUpdateAvailability.Available;status.Value=Snapshot("open",3);service.Retry();
                    yield return Settle();Assert.True(play.Blocking);Assert.False(service.Blocking);
                    yield return Capture("actualizar",size);
                }
                finally {if(host!=null)UnityEngine.Object.DestroyImmediate(host);view.RestoreSelection();}
                yield return view.WaitForRestoration();
            }
        }
        finally{GameText.SetLanguage(spanish);if(ownedEvents!=null)UnityEngine.Object.DestroyImmediate(ownedEvents);}
    }
    static ServiceStatusSnapshot Snapshot(string phase,int revision)=>new ServiceStatusSnapshot{
        schemaVersion=1,revision=revision,serverUnixMs=1000000,phase=phase,
        maintenanceId=phase=="open"?"":"qa",startsAtUnixMs=phase=="open"?0:phase=="draining"?1600000:999999,
        estimatedEndAtUnixMs=phase=="open"?0:2200000,minimumAndroidVersionCode=3};
    static IEnumerator Settle(){Canvas.ForceUpdateCanvases();for(int i=0;i<8;i++)yield return null;}
    static IEnumerator Capture(string name,Vector2Int size)
    {
        string folder=Environment.GetEnvironmentVariable("MOE_SERVICE_CAPTURES");
        if(string.IsNullOrEmpty(folder))folder=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","service-gates");
        Directory.CreateDirectory(folder);string path=Path.Combine(folder,name+"-"+size.x+"x"+size.y+".png");
        ScreenCapture.CaptureScreenshot(path);float deadline=Time.realtimeSinceStartup+8;
        while(!File.Exists(path)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.True(File.Exists(path),path);
    }
}
