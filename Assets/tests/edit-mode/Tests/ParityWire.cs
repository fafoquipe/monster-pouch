// Explicit public-field wire format; uses the project's existing Newtonsoft package.
// Unity JsonUtility's null/default normalization is deliberately not used at the boundary.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace MonsterPouch.ServerParity
{
    public static class ParityWire
    {
        sealed class UnityComponents:JsonConverter
        {
            public override bool CanConvert(Type type)=>type==typeof(Vector2Int)||type==typeof(Vector2)||type==typeof(Vector3)||type==typeof(Color);
            public override void WriteJson(JsonWriter writer,object value,JsonSerializer serializer)
            {
                writer.WriteStartObject();
                if(value is Vector2Int i){writer.WritePropertyName("x");writer.WriteValue(i.x);writer.WritePropertyName("y");writer.WriteValue(i.y);}
                else if(value is Vector2 v){Component(writer,"x",v.x);Component(writer,"y",v.y);}
                else if(value is Vector3 v3){Component(writer,"x",v3.x);Component(writer,"y",v3.y);Component(writer,"z",v3.z);}
                else if(value is Color c){Component(writer,"r",c.r);Component(writer,"g",c.g);Component(writer,"b",c.b);Component(writer,"a",c.a);}
                else throw new JsonSerializationException("Unsupported Unity component type");
                writer.WriteEndObject();
            }
            static void Component(JsonWriter writer,string name,float value)
            {writer.WritePropertyName(name);writer.WriteValue("f32:"+BitConverter.ToInt32(BitConverter.GetBytes(value),0).ToString("X8",System.Globalization.CultureInfo.InvariantCulture));}
            static float ReadFloat(JObject json,string name)
            {
                var token=json[name];string value=token.Type==JTokenType.String?token.Value<string>():null;
                if(value==null||value.Length!=12||!value.StartsWith("f32:",StringComparison.Ordinal))throw new JsonSerializationException("Expected explicit f32 component "+name);
                int bits=int.Parse(value.Substring(4),System.Globalization.NumberStyles.HexNumber,System.Globalization.CultureInfo.InvariantCulture);
                return BitConverter.ToSingle(BitConverter.GetBytes(bits),0);
            }
            public override object ReadJson(JsonReader reader,Type type,object existing,JsonSerializer serializer)
            {
                var json=JObject.Load(reader);string[] names=type==typeof(Color)?new[]{"r","g","b","a"}:type==typeof(Vector3)?new[]{"x","y","z"}:new[]{"x","y"};
                if(json.Properties().Count()!=names.Length||names.Any(name=>json[name]==null))throw new JsonSerializationException("Missing/unexpected Unity components for "+type.Name);
                if(type==typeof(Vector2Int))
                {
                    if(names.Any(name=>json[name].Type!=JTokenType.Integer))throw new JsonSerializationException("Vector2Int requires integral components");
                    return new Vector2Int(json.Value<int>("x"),json.Value<int>("y"));
                }
                if(type==typeof(Vector2))return new Vector2(ReadFloat(json,"x"),ReadFloat(json,"y"));
                if(type==typeof(Vector3))return new Vector3(ReadFloat(json,"x"),ReadFloat(json,"y"),ReadFloat(json,"z"));
                return new Color(ReadFloat(json,"r"),ReadFloat(json,"g"),ReadFloat(json,"b"),ReadFloat(json,"a"));
            }
        }
        sealed class PublicFields:DefaultContractResolver
        {
            protected override IList<JsonProperty> CreateProperties(Type type,MemberSerialization mode)
            {
                return type.GetFields(BindingFlags.Public|BindingFlags.Instance).Where(f=>!f.IsStatic)
                    .OrderBy(f=>f.Name,StringComparer.Ordinal).Select(f=>{var p=base.CreateProperty(f,MemberSerialization.OptIn);p.Ignored=false;p.Readable=true;p.Writable=true;return p;}).ToList();
            }
        }
        static readonly JsonSerializerSettings Settings=new JsonSerializerSettings
        {
            ContractResolver=new PublicFields(),TypeNameHandling=TypeNameHandling.None,
            NullValueHandling=NullValueHandling.Include,MissingMemberHandling=MissingMemberHandling.Error,
            PreserveReferencesHandling=PreserveReferencesHandling.Objects,ReferenceLoopHandling=ReferenceLoopHandling.Error,
            MaxDepth=128,Culture=System.Globalization.CultureInfo.InvariantCulture,
            Converters=new List<JsonConverter>{new UnityComponents()}
        };
        public static string Write(object value)=>JsonConvert.SerializeObject(value,Formatting.Indented,Settings);
        public static T Read<T>(string json)=>JsonConvert.DeserializeObject<T>(json,Settings);
    }
}
