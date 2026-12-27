#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using MonsterPouch.Gameplay.Profiles;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Local.Tests
{
    public sealed class OnlineGeneralShopLinkerTests
    {
        [Test] public void AndroidPreservationCoversExactlyTheNativeWireModelGraph()
        {
            var needed=new HashSet<Type>();
            void Visit(Type type,bool quote)
            {
                if(type.IsArray){Visit(type.GetElementType(),quote);return;}
                if(type==typeof(string)||type.IsPrimitive||type==typeof(decimal))return;
                Assert.IsTrue(type.Namespace?.StartsWith("MonsterPouch.Gameplay",StringComparison.Ordinal)==true,type.FullName);
                if(!needed.Add(type)||type.IsEnum)return;
                foreach(var f in type.GetFields(BindingFlags.Instance|BindingFlags.Public).Where(f=>!f.IsNotSerialized))Visit(f.FieldType,quote);
                if(quote)foreach(var p in type.GetProperties(BindingFlags.Instance|BindingFlags.Public).Where(p=>p.GetMethod!=null&&p.GetIndexParameters().Length==0&&!p.CanWrite))Visit(p.PropertyType,true);
            }
            Visit(typeof(GuestShopQuote),true);Visit(typeof(GuestWalletEvent),false);
            var document=XDocument.Load(Path.Combine(Application.dataPath,"scripts/local/link.xml"));
            var assembly=document.Root.Elements("assembly").Single();
            Assert.AreEqual(typeof(GuestShopQuote).Assembly.GetName().Name,(string)assembly.Attribute("fullname"));
            Assert.IsNull(assembly.Attribute("preserve"),"Do not preserve the complete gameplay assembly.");
            var declared=assembly.Elements("type").ToArray();
            Assert.IsTrue(declared.All(t=>(string)t.Attribute("preserve")=="all"));
            CollectionAssert.AreEquivalent(needed.Select(t=>t.FullName).ToArray(),declared.Select(t=>(string)t.Attribute("fullname")).ToArray(),
                "A newly reflected native field/type needs an explicit linker declaration before Android release.");
        }
    }
}
#endif
