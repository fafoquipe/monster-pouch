using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using UnityEditor;
using UnityEngine;

// Presentation helpers only. BalanceText remains the single language preference.
// Keys are serialized names, never translated values or replacements for IDs.
public static class BalanceEditorLabels
{
    static readonly Dictionary<string,string[]> Fields=new Dictionary<string,string[]>(StringComparer.Ordinal) {
        {"Attack",new[]{"Attack","Ataque"}},
        {"Ability",new[]{"Ability","Habilidad"}},
        {"Upgrades",new[]{"Tricks","Trucos"}},
        {"Characters",new[]{"Characters","Personajes"}},
        {"AttackKind",new[]{"Attack type","Tipo de ataque"}},
        {"AttackRange",new[]{"Attack range (tiles)","Alcance de ataque (casillas)"}},
        {"AttackInterval",new[]{"Attack interval (s)","Intervalo de ataque (s)"}},
        {"AttackWindup",new[]{"Attack preparation (s)","Preparación del ataque (s)"}},
        {"AttackHold",new[]{"Impact pose (s)","Pose de impacto (s)"}},
        {"AttackRecovery",new[]{"Recovery (s)","Recuperación (s)"}},
        {"Trigger",new[]{"Trigger","Disparador"}},
        {"Stacking",new[]{"Stacking","Acumulación"}},
        {"Target",new[]{"Target","Objetivo"}},
        {"Area",new[]{"Area","Área"}},
        {"Shape",new[]{"Shape","Forma"}},
        {"SquareSize",new[]{"Side N (tiles)","Lado N (casillas)"}},
        {"DiamondRadius",new[]{"Radius N (tiles)","Radio N (casillas)"}},
        {"IncludeCenter",new[]{"Include center tile","Incluir casilla central"}},
        {"Frenzy",new[]{"Final frenzy","Frenesí final"}},
        {"RoundUI",new[]{"Round presentation","Presentación entre rondas"}},
        {"RoundIncome",new[]{"Income by round","Ingresos por ronda"}},
        {"ReturnSoldCopies",new[]{"Return sold copies to pool","Devolver copias vendidas al conjunto"}},
        {"TeamWhelpLimit",new[]{"Whelp type limit","Límite de tipos de Whelp"}},
        {"BlueDeployment",new[]{"Blue deployment","Despliegue azul"}},
        {"RedDeployment",new[]{"Red deployment","Despliegue rojo"}},
        {"Enabled",new[]{"Enabled","Activo"}},
        {"DurationSeconds",new[]{"Duration (s)","Duración (s)"}},
        {"OffensiveMultiplier",new[]{"Offensive multiplier","Multiplicador ofensivo"}},
        {"DefensiveMultiplier",new[]{"Defense and control multiplier","Multiplicador defensivo y de control"}},
        {"AttackSpeedMultiplier",new[]{"Attack speed multiplier","Multiplicador de velocidad de ataque"}},
        {"MoveSpeedMultiplier",new[]{"Movement speed multiplier","Multiplicador de velocidad de movimiento"}},
        {"maxRoundsToWin",new[]{"Wins required","Victorias para ganar"}},
        {"delayBeforeBetweenRoundsUI",new[]{"Pause after combat (s)","Pausa tras combate (s)"}},
        {"betweenRoundsPanelAnimationDuration",new[]{"Card entrance (s)","Entrada de tarjetas (s)"}},
        {"flagStampAnimationDuration",new[]{"Flag stamp (s)","Estampa de banderita (s)"}},
        {"delayAfterFlagStamp",new[]{"Pause after stamp (s)","Pausa tras estampa (s)"}},
        {"nextRoundStartDelay",new[]{"Transition to next round (s)","Salida a siguiente ronda (s)"}},
        {"victoryConfettiDuration",new[]{"Victory confetti (s)","Confeti de victoria (s)"}},
        {"timeoutBannerDuration",new[]{"Timeout banner (s)","Cartel de tiempo agotado (s)"}},
        {"healthComparisonDuration",new[]{"Health tiebreaker bars (s)","Barras del desempate por vida (s)"}},
        {"tiebreakRollGainDb",new[]{"Drumroll volume (dB)","Volumen del redoble (dB)"}},
        {"timerPositionOffset",new[]{"Timer offset","Desplazamiento del reloj"}},
        {"roundLabelPositionOffset",new[]{"Round label offset","Desplazamiento del rótulo de ronda"}},
        {"spacingBetweenFlags",new[]{"Flag spacing","Separación de banderitas"}},
        {"enemyPanelPosition",new[]{"Enemy panel (X, Y)","Panel enemigo (X, Y)"}},
        {"playerPanelPosition",new[]{"Player panel (X, Y)","Panel jugador (X, Y)"}},
        {"Frames",new[]{"Frames","Fotogramas"}},
        {"UpWidth",new[]{"Up width (tiles)","Arriba: anchura (casillas)"}},
        {"UpDepth",new[]{"Up depth (tiles)","Arriba: profundidad (casillas)"}},
        {"RightWidth",new[]{"Right width (tiles)","Derecha: anchura (casillas)"}},
        {"RightDepth",new[]{"Right depth (tiles)","Derecha: profundidad (casillas)"}},
        {"DownWidth",new[]{"Down width (tiles)","Abajo: anchura (casillas)"}},
        {"DownDepth",new[]{"Down depth (tiles)","Abajo: profundidad (casillas)"}},
        {"LeftWidth",new[]{"Left width (tiles)","Izquierda: anchura (casillas)"}},
        {"LeftDepth",new[]{"Left depth (tiles)","Izquierda: profundidad (casillas)"}},
    };
    static readonly Dictionary<string,string[]> Enums=new Dictionary<string,string[]>(StringComparer.Ordinal) {
        {"Melee",new[]{"Melee","Cuerpo a cuerpo"}},
        {"Ranged",new[]{"Ranged","A distancia"}},
        {"NearestReachable",new[]{"Nearest reachable","Más cercano alcanzable"}},
        {"FarthestReachable",new[]{"Farthest reachable","Más lejano alcanzable"}},
        {"LowestHealth",new[]{"Lowest health","Menor vida"}},
        {"MostMissingHealth",new[]{"Most missing health","Más vida perdida"}},
        {"Front",new[]{"1 · Front","1 · Frente"}},
        {"FrontMiddle",new[]{"2 · Front-middle","2 · Segunda fila"}},
        {"Middle",new[]{"3 · Middle","3 · Centro"}},
        {"BackMiddle",new[]{"4 · Back-middle","4 · Cuarta fila"}},
        {"Back",new[]{"5 · Back","5 · Fondo"}},
        {"Passive",new[]{"Passive","Pasiva"}},
        {"Energy",new[]{"Energy","Energía"}},
        {"EveryAttacks",new[]{"Every N attacks","Cada N ataques"}},
        {"Time",new[]{"Time","Tiempo"}},
        {"BasicHits",new[]{"Basic hits","Impactos básicos"}},
        {"Kills",new[]{"Kills","Eliminaciones"}},
        {"RefreshStrongest",new[]{"Refresh strongest","Renovar el más fuerte"}},
        {"Accumulate",new[]{"Accumulate","Acumular"}},
        {"Self",new[]{"Self","Propio personaje"}},
        {"NearestAlly",new[]{"Nearest ally","Aliado más cercano"}},
        {"NearestEnemy",new[]{"Nearest enemy","Enemigo más cercano"}},
        {"AlliesInArea",new[]{"Allies in area","Aliados en el área"}},
        {"EnemiesInArea",new[]{"Enemies in area","Enemigos en el área"}},
        {"Original",new[]{"Original","Original"}},
        {"Square",new[]{"Square","Cuadrado"}},
        {"Cross",new[]{"Cross","Cruz"}},
        {"Diamond",new[]{"Diamond","Rombo"}},
        {"Legacy",new[]{"Legacy","Heredado"}},
        {"AlternatingHop",new[]{"Alternating hop","Saltos alternos"}},
        {"WholeBodyHop",new[]{"Whole-body hop","Salto de cuerpo completo"}},
        {"Flying",new[]{"Flying","Vuelo"}},
        {"North",new[]{"North","Norte"}},
        {"NorthEast",new[]{"Northeast","Noreste"}},
        {"East",new[]{"East","Este"}},
        {"SouthEast",new[]{"Southeast","Sureste"}},
        {"South",new[]{"South","Sur"}},
        {"SouthWest",new[]{"Southwest","Suroeste"}},
        {"West",new[]{"West","Oeste"}},
        {"NorthWest",new[]{"Northwest","Noroeste"}},
    };
    static readonly Dictionary<string,string[]> Help=new Dictionary<string,string[]>(StringComparer.Ordinal) {
        {"IQSpeed",new[]{"Priority when contesting tiles and reaction after losing a target: IQ 1 = 1 s, IQ 5 = 0.6 s, IQ 10 or more = 0.1 s. The animation cancels immediately.","Prioridad al disputar casillas y reacción al perder un objetivo: IQ 1 = 1 s, IQ 5 = 0,6 s, IQ 10 o más = 0,1 s. La animación se cancela inmediatamente."}},
        {"ProjectileSpeed",new[]{"Tiles per second. Instant rays have no travel time.","Casillas por segundo. Los rayos instantáneos no tienen tiempo de viaje."}},
        {"AttackHold",new[]{"Seconds holding the impact pose. -1 inherits the character setting; 0 removes the phase.","Segundos manteniendo la pose de golpe. -1 hereda el ajuste del personaje; 0 elimina la fase."}},
        {"AttackRecovery",new[]{"Seconds to recover from the hit. -1 inherits the character setting; 0 removes the phase.","Segundos para retraer el golpe. -1 hereda el ajuste del personaje; 0 elimina la fase."}},
        {"LethalEveryHits",new[]{"Every N landed impacts kill the target regardless of armor; 0 disables it.","Cada N impactos acertados derrota al objetivo independientemente de la armadura; 0 lo desactiva."}},
        {"RoundUI",new[]{"Required wins and round presentation. Timings are independent of the interface.","Victorias necesarias y presentación entre rondas. Los tiempos no dependen de la interfaz."}},
        {"RoundIncome",new[]{"Provisional starting balance: 6, 4, 3, 2 and 1. Repeats the last value.","Balance inicial provisional: 6, 4, 3, 2 y 1. Se repite el último valor."}},
        {"ReturnSoldCopies",new[]{"Provisional rule: sold purchased copies return to the available pool.","Regla provisional: al vender, las copias compradas vuelven al conjunto disponible."}},
        {"TeamWhelpLimit",new[]{"Maximum Whelp types selected for a match; the catalog may be larger.","Máximo de tipos de Whelp elegidos para una partida; el catálogo puede ser mayor."}},
        {"Characters",new[]{"Individual balance sources. Units retains the earlier format for migration and compatibility.","Fuentes de balance individuales. Units conserva el formato anterior para migración y compatibilidad."}},
    };
    public static string Field(string key,bool spanish)=>Fields.TryGetValue(key,out var p)?p[spanish?1:0]:ObjectNames.NicifyVariableName(key);
    public static string EnumName(string key,bool spanish)=>Enums.TryGetValue(key,out var p)?p[spanish?1:0]:ObjectNames.NicifyVariableName(key);
    public static string Tooltip(string key,string fallback)=>Help.TryGetValue(key,out var p)?BalanceText.L(p[0],p[1]):fallback;
    public static string EffectName(EffectCatalogEntry entry)=>entry.Id==RuleEffectId.Triumph?BalanceText.L("Triumph","Triunfo"):BalanceText.L(entry.English,entry.Spanish);
    public static string Consumer(EffectCatalogEntry entry)=>entry.Id==RuleEffectId.Triumph?
        BalanceText.L("Defeating an enemy activates that character's Triumph effects.","Al derrotar a un rival, activa los efectos de Triunfo de ese personaje."):
        EffectGlossary.Meaning(entry.Id,BalanceText.Spanish);
    public static string[] FacingNames()=>new[]{"North","NorthEast","East","SouthEast","South","SouthWest","West","NorthWest"}.Select(k=>EnumName(k,BalanceText.Spanish)).ToArray();

    // Only known UI errors are translated; original diagnostics stay in the Console.
    public static string TranslationError(string error)
    {
        if(error=="Install the local tools/editor-translation engine first. No external service was contacted.")
            return BalanceText.L("Install the local tools/editor-translation engine first. No external service was contacted.","Instala primero el motor local tools/editor-translation. No se contactó ningún servicio externo.");
        if(error=="Local translation timed out; no translation was replaced.")
            return BalanceText.L("Local translation timed out; no translation was replaced.","La traducción local agotó el tiempo de espera; no se sustituyó ninguna traducción.");
        if(error=="Local translator returned no translatedText.")
            return BalanceText.L("The local translator returned no translated name.","El traductor local no devolvió un nombre traducido.");
        return BalanceText.L("Check the Console for the local translator's technical details.","Consulta la consola para ver los detalles técnicos del traductor local.");
    }
    public static string PreviewError(string error)
    {
        if(error=="Missing potted flower artwork.")return BalanceText.L("Missing potted flower artwork.","Falta el arte de la flor en maceta.");
        if(error=="This character has no summon artwork.")return BalanceText.L("This character has no summon artwork.","Este personaje no tiene arte de invocación.");
        return BalanceText.L("Preview unavailable. Check the assigned artwork and the Console for technical details.","Vista previa no disponible. Revisa el arte asignado y la consola para ver los detalles técnicos.");
    }

    public static void Draw(SerializedProperty property,string title=null)
    {
        if(property==null)return;
        var label=new GUIContent(title??BalanceText.Field(property.name),Tooltip(property.name,property.tooltip));
        if(property.isArray&&property.propertyType!=SerializedPropertyType.String)
        {
            property.isExpanded=EditorGUILayout.Foldout(property.isExpanded,label,true);
            if(!property.isExpanded)return;
            using(new EditorGUI.IndentLevelScope())
            {
                EditorGUI.BeginChangeCheck();
                int count=EditorGUILayout.IntField(BalanceText.L("Count","Cantidad"),property.arraySize);
                if(EditorGUI.EndChangeCheck())property.arraySize=Mathf.Max(0,count);
                for(int i=0;i<property.arraySize;i++)Draw(property.GetArrayElementAtIndex(i),BalanceText.L("Element ","Elemento ")+(i+1));
            }
        }
        else if(property.propertyType==SerializedPropertyType.Generic)
        {
            property.isExpanded=EditorGUILayout.Foldout(property.isExpanded,label,true);
            if(!property.isExpanded)return;
            using(new EditorGUI.IndentLevelScope())
            {
                var child=property.Copy();var end=property.GetEndProperty();
                if(child.NextVisible(true))do {if(SerializedProperty.EqualContents(child,end))break;Draw(child);}while(child.NextVisible(false));
            }
        }
        else if(property.propertyType==SerializedPropertyType.Enum)
        {
            // Preserve unknown stored values on repaint and on a language change.
            // Display order follows enumNames, never localized alphabetical order.
            EditorGUI.BeginChangeCheck();
            int next=EditorGUILayout.Popup(label,property.enumValueIndex,property.enumNames.Select(k=>EnumName(k,BalanceText.Spanish)).ToArray());
            if(EditorGUI.EndChangeCheck()&&next>=0&&next<property.enumNames.Length)property.enumValueIndex=next;
        }
        else EditorGUILayout.PropertyField(property,label,false);
    }
}
