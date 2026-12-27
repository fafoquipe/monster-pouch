using System;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MonsterPouch.Local
{
    // This quote is scoped to one signed-in profile and revision. Only the server can spend it.
    public sealed class PlayerNameState
    {
        public const int Cost=100;
        public readonly string Self,Name;
        public readonly bool Chosen,Free;
        public readonly long Balance,Revision;
        public PlayerNameState(string self,string name,bool chosen,bool free,long balance,long revision)
        {Self=self;Name=name;Chosen=chosen;Free=free;Balance=balance;Revision=revision;}
        public static string Clean(string value)
        {
            if(value==null)return "";
            try {
                var name=string.Join(" ",value.Normalize(NormalizationForm.FormC).Split((char[])null,StringSplitOptions.RemoveEmptyEntries));
                return PlazaWire.Plain(name,1,20)&&name.IndexOf("ugs:",StringComparison.OrdinalIgnoreCase)<0?name:"";
            }
            catch(ArgumentException){return "";}
        }
    }
    public interface IPlayerNameBinding
    {
        Task<PlayerNameState> NameViewAsync(string hint,CancellationToken cancel);
        Task<PlayerNameState> RenameAsync(PlayerNameState quote,string name,bool confirmCost,CancellationToken cancel);
    }
    public sealed partial class ExistingCanonicalLobbyProfileBinding:IPlayerNameBinding
    {
        public Task<PlayerNameState> NameViewAsync(string hint,CancellationToken cancel)
        {
            if(!IsCurrent)throw new OperationCanceledException();
            return reader.NameViewAsync(hint,cancel);
        }
        public Task<PlayerNameState> RenameAsync(PlayerNameState quote,string name,bool confirmCost,CancellationToken cancel)
        {
            if(!IsCurrent)throw new OperationCanceledException();
            return reader.RenameAsync(quote,name,confirmCost,cancel);
        }
    }
    public sealed partial class OnlineCanonicalProfileClient:IPlayerNameBinding
    {
        public Task<PlayerNameState> NameViewAsync(string hint,CancellationToken cancel)
        {
            var clean=PlayerNameState.Clean(hint);
            return SendPlayerName(clean.Length>0?clean:"Player One",null,"",false,cancel);
        }
        public Task<PlayerNameState> RenameAsync(PlayerNameState quote,string name,bool confirmCost,CancellationToken cancel)
        {
            if(quote==null||string.IsNullOrEmpty(name)||PlayerNameState.Clean(name)!=name||name==quote.Name||
                quote.Free==confirmCost||confirmCost&&quote.Balance<PlayerNameState.Cost)
                throw new ArgumentException("invalid-rename");
            return SendPlayerName(quote.Name,quote,name,confirmCost,cancel);
        }
        async Task<PlayerNameState> SendPlayerName(string hint,PlayerNameState quote,string desired,bool paid,CancellationToken cancel)
        {
            await serial.WaitAsync(cancel);
            try
            {
                Guard();cancel.ThrowIfCancellationRequested();
                if(quote!=null&&(plazaSelf!=quote.Self||quote.Revision<plazaRevision||Last!=null&&quote.Revision<Last.Revision))
                    throw new OnlineCanonicalProfileFault("plaza_stale",409);
                var body="{\"action\":"+Q(quote==null?"nameView":"rename")+",\"requestId\":"+Q(Guid.NewGuid().ToString("N"))+
                    ",\"room\":\"\",\"name\":"+Q(hint)+",\"avatar\":\"profile-neutral\",\"text\":"+Q(desired)+
                    ",\"target\":\"\",\"flag\":"+(paid?"1":"0")+",\"revision\":"+(quote?.Revision??0).ToString(CultureInfo.InvariantCulture)+"}";
                using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel,lifetime.Token))
                {
                    stop.CancelAfter(8000);
                    string token=await TokenAsync(stop.Token);
                    var response=await transport.PostAsync(endpoint+"/v2/match/plaza",token,body,PlazaMaxResponseBytes,stop.Token);
                    stop.Token.ThrowIfCancellationRequested();await TokenAsync(stop.Token);Guard();
                    PlazaWire.Require(response!=null&&response.Body!=null&&response.ContentType!=null&&
                        response.ContentType.Split(';')[0].Trim().Equals("application/json",StringComparison.OrdinalIgnoreCase)&&
                        Encoding.UTF8.GetByteCount(response.Body)<=2048);
                    var root=OnlineAuthorityJson.Parse(response.Body,2048);
                    if(response.Status!=200)
                    {
                        root.Keys("error");string code=root.Get("error").String();
                        throw new OnlineCanonicalProfileFault(code=="plaza_invalid"||code=="plaza_insufficient"||code=="plaza_stale"||code=="plaza_name_taken"?
                            code:"canonical-server-rejected",response.Status);
                    }
                    root.Keys("self,name,chosen,free,balance,revision");
                    var result=new PlayerNameState(root.Get("self").String(),root.Get("name").String(),
                        root.Get("chosen").Boolean(),root.Get("free").Boolean(),root.Get("balance").Integer(),root.Get("revision").Integer());
                    PlazaWire.Require(PlazaWire.Id(result.Self)&&(plazaSelf==null||plazaSelf==result.Self)&&
                        result.Name.Length>0&&PlayerNameState.Clean(result.Name)==result.Name&&
                        (result.Chosen||result.Free&&(result.Name=="Player One"||result.Name=="Jugador"))&&
                        result.Revision>=plazaRevision&&(Last==null||result.Revision>Last.Revision||
                            result.Revision==Last.Revision&&result.Balance==Last.EarnedSaturnkens));
                    if(quote!=null)PlazaWire.Require(result.Name==desired&&result.Revision==quote.Revision+1&&
                        result.Chosen&&result.Free==!quote.Chosen&&result.Balance==quote.Balance-(paid?PlayerNameState.Cost:0));
                    stop.Token.ThrowIfCancellationRequested();Guard();
                    plazaSelf=result.Self;plazaRevision=result.Revision;
                    return result;
                }
            }
            catch(OperationCanceledException){throw;}
            catch(OnlineCanonicalProfileFault){throw;}
            catch(Exception){throw new OnlineCanonicalProfileFault("invalid-name-response");}
            finally{serial.Release();}
        }
    }
}
