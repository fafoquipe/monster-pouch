using System;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace MonsterPouch.Local
{
    public sealed class ServiceStatusClient : IServiceStatusProvider
    {
        [Serializable] public sealed class Config { public string url; }
        readonly string endpoint;
        public ServiceStatusClient(string endpoint)
        {
            if(!Uri.TryCreate(endpoint,UriKind.Absolute,out var uri)||uri.Scheme!="https"||!string.IsNullOrEmpty(uri.UserInfo)||!string.IsNullOrEmpty(uri.Fragment)||!string.IsNullOrEmpty(uri.Query)||uri.AbsolutePath!="/v1/service-status")
                throw new ArgumentException("Invalid service status HTTPS endpoint");
            this.endpoint=endpoint;
        }
        public IServiceStatusQuery Query()=>new Request(endpoint);
        sealed class LimitedBody : DownloadHandlerScript
        {
            readonly byte[] body=new byte[4096];public int Count;public bool Overflow;
            public LimitedBody():base(new byte[1024]){}
            protected override bool ReceiveData(byte[] data,int length)
            {
                if(length==0)return true;
                if(data==null||length<0||length>body.Length-Count){Overflow=true;return false;}
                Buffer.BlockCopy(data,0,body,Count,length);Count+=length;return true;
            }
            public string Json()=>new UTF8Encoding(false,true).GetString(body,0,Count);
        }
        sealed class Request : IServiceStatusQuery
        {
            UnityWebRequest request;readonly LimitedBody body;
            ServiceStatusSnapshot snapshot;bool finished,success;
            public Request(string endpoint)
            {
                body=new LimitedBody();request=new UnityWebRequest(endpoint,"GET",body,null);
                request.redirectLimit=0;request.timeout=12;request.SetRequestHeader("Accept","application/json");request.SetRequestHeader("Cache-Control","no-cache");request.SendWebRequest();
            }
            public bool IsDone
            {
                get
                {
                    if(finished)return true;if(!request.isDone)return false;
                    try
                    {
                        var type=request.GetResponseHeader("Content-Type");
                        success=request.result==UnityWebRequest.Result.Success&&request.responseCode==200&&!body.Overflow&&body.Count>0&&type!=null&&type.StartsWith("application/json",StringComparison.OrdinalIgnoreCase);
                        if(success){var json=body.Json();success=ServiceStatusPolicy.ExactJsonFields(json);if(success){snapshot=JsonUtility.FromJson<ServiceStatusSnapshot>(json);success=ServiceStatusPolicy.Valid(snapshot);}}
                    }
                    catch{success=false;}
                    finally{finished=true;request.Dispose();request=null;}
                    return true;
                }
            }
            public bool Succeeded=>finished&&success;
            public ServiceStatusSnapshot Result=>snapshot;
            public void Cancel(){if(finished)return;finished=true;success=false;request.Abort();request.Dispose();request=null;}
        }
    }
}
