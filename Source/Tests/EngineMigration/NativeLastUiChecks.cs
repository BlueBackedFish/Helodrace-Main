using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text.Json;
using HarmonyLib;
using Helodrace.ResearchUI;
using RimWorld;
using RimWorld.Planet;
using Verse;
using GR=UnityEngine.Rect;

namespace Helodrace.Tests
{
    internal static partial class NativeWindowSubmissionChecks
    {
        private static bool lastUiActive,lastClickAway,lastCanvasAccepted;
        private static float lastOverflow;
        private static MainTabWindow_Research lastResearchWindow;
        private static int lastResearchFrames,lastCanvasCalls,lastTabCalls,lastCloseCalls,lastMessages;
        private static readonly HashSet<string> lastTabAdapterSites=new();
        private sealed class ForeignResearchWindow:MainTabWindow_Research { }
        private static T LastBare<T>()=>(T)RuntimeHelpers.GetUninitializedObject(typeof(T));
        private static bool LastMessage(string __0){if(!lastUiActive||!active)return true;lastMessages++;Add("message",default,__0);return false;}
        private static bool LastClose(Window __instance){if(!lastUiActive||!active)return true;lastCloseCalls++;Add("window-close",default,__instance.GetType().Name);return false;}
        private static bool LastOverflow(GR __0,List<TabRecord> __1,float __2,float __3,ref float __result)
        {if(!lastUiActive||!active)return true;Add("overflow-height",__0,null,__1.Count,__2,__3);__result=lastOverflow;return false;}
        private static bool LastTabs(GR __0,List<TabRecord> __1,float __2,float __3,ref TabRecord __result)
        {
            if(!lastUiActive||!active)return true;lastTabCalls++;Add("tabs-overflow",__0,null,__1.Count,__2,__3);
            if(lastClickAway)AccessTools.Field(typeof(MainTabWindow_Research),"curTabInt").SetValue(lastResearchWindow,ResearchTabDefOf.Main);__result=null;return false;
        }
        private static bool LastCanvas(Window __0,Waylith.Math.Rect __1,ref bool __result)
        {if(!lastUiActive||!active)return true;if(__0!=lastResearchWindow)throw new InvalidOperationException("Research viewport delivered to wrong window.");lastCanvasCalls++;Add("research-canvas",new GR(__1.x,__1.y,__1.width,__1.height));__result=lastCanvasAccepted;return false;}
        private static float LastOverflowBoundary(GR rect,List<TabRecord> tabs,float min,float max)
        {float result=0;return LastOverflow(rect,tabs,min,max,ref result)?TabDrawer.GetOverflowTabHeight(rect,tabs,min,max):result;}
        private static TabRecord LastTabsBoundary(GR rect,List<TabRecord> tabs,float min,float max)
        {TabRecord result=null;return LastTabs(rect,tabs,min,max,ref result)?TabDrawer.DrawTabsOverflow(rect,tabs,min,max):result;}
        private static IEnumerable<CodeInstruction> LastResearchCalls(IEnumerable<CodeInstruction> instructions,MethodBase __originalMethod)
        {
            foreach(CodeInstruction instruction in instructions)
            {
                if(instruction.opcode==OpCodes.Call&&instruction.operand is MethodInfo method&&method.DeclaringType==typeof(TabDrawer)&&method.IsGenericMethod&&method.GetGenericArguments().Single()==typeof(TabRecord))
                {
                    string adapter=method.Name=="GetOverflowTabHeight"?nameof(LastOverflowBoundary):method.Name=="DrawTabsOverflow"?nameof(LastTabsBoundary):null;
                    if(adapter!=null){lastTabAdapterSites.Add(__originalMethod.DeclaringType.FullName+":"+method.Name);instruction.operand=typeof(NativeWindowSubmissionChecks).GetMethod(adapter,All);}
                }
                yield return instruction;
            }
        }
        private static void LastResearchCases()
        {
            MainTabWindow_Research a=LastBare<MainTabWindow_Research>(),e=LastBare<MainTabWindow_Research>(),fa=LastBare<ForeignResearchWindow>(),fe=LastBare<ForeignResearchWindow>();
            if(!FrozenLastUi.ResearchWindowCompatibility.Vanilla.IsActive(a))throw new InvalidOperationException("Actual vanilla research host is not active.");
            FieldInfo tabField=AccessTools.Field(typeof(MainTabWindow_Research),"tabs"),current=AccessTools.Field(typeof(MainTabWindow_Research),"curTabInt");Type recordType=tabField.FieldType.GetGenericArguments()[0];ResearchTabDef helodTab=DefDatabase<ResearchTabDef>.GetNamed("HelodTechTab");
            foreach(GR rect in new[]{new GR(0,0,620,430),new GR(12.125f,-3.5f,630.75f,470.125f),new GR(0,0,0,0),new GR(-40,20,-300,-100)})foreach(float maxX in new[]{-100f,0,50,400,900,rect.x+rect.width})foreach(float overflow in new[]{-1f,0,30,90})foreach(int count in new[]{0,1,8})foreach(int guard in new[]{0,1,2})foreach(bool away in new[]{false,true})foreach(bool accepted in new[]{false,true})
            {
                var aw=guard==2?fa:a;var ew=guard==2?fe:e;lastOverflow=overflow;lastClickAway=away;lastCanvasAccepted=accepted;
                foreach(var window in new[]{aw,ew}){var tabs=(IList)Activator.CreateInstance(tabField.FieldType);for(int i=0;i<count;i++)tabs.Add(RuntimeHelpers.GetUninitializedObject(recordType));tabField.SetValue(window,tabs);current.SetValue(window,guard==1?ResearchTabDefOf.Main:helodTab);}
                bool ar=false,er=false;
                Frame(()=>{lastResearchWindow=aw;ar=ResearchWorkspaceWindowPatch.Prefix(aw,rect,maxX);Add("research-after",default,aw.CurTab?.defName,ar?1:0);},()=>{lastResearchWindow=ew;er=FrozenLastUi.ResearchWorkspaceWindowPatch.Prefix(ew,rect,maxX);Add("research-after",default,ew.CurTab?.defName,er?1:0);});
                if(ar!=er||aw.CurTab!=ew.CurTab)throw new InvalidOperationException("Research wrapper return/tab state changed.");if(guard!=0&&!ar)throw new InvalidOperationException("Research non-Helod/foreign guard must preserve vanilla drawing.");if(guard==0&&ar!=(!away&&!accepted))throw new InvalidOperationException("Research tab-switch/canvas return expectation failed.");lastResearchFrames++;
            }
            lastResearchWindow=null;
        }
        internal static void RunLastUi(string output,Action<bool,string> check)
        {
            var h=new Harmony("Helodrace.Tests.NativeLastUi");InstallUi(h,closePrefix:nameof(LastClose));int tick=Find.TickManager.TicksGame;
            foreach(MethodInfo method in AccessTools.GetDeclaredMethods(typeof(Messages)).Where(m=>m.Name=="Message"&&m.GetParameters().Length>0&&m.GetParameters()[0].ParameterType==typeof(string)))h.Patch(method,prefix:new HarmonyMethod(typeof(NativeWindowSubmissionChecks),nameof(LastMessage)));
            foreach(Type type in new[]{typeof(ResearchWorkspaceWindowPatch),typeof(FrozenLastUi.ResearchWorkspaceWindowPatch)})h.Patch(AccessTools.Method(type,"Prefix"),transpiler:new HarmonyMethod(typeof(NativeWindowSubmissionChecks),nameof(LastResearchCalls)));
            h.Patch(AccessTools.Method(typeof(ResearchWindowCompatibility),"TryDraw"),prefix:new HarmonyMethod(typeof(NativeWindowSubmissionChecks),nameof(LastCanvas)));
            active=lastUiActive=true;clickButtons=false;
            try
            {
                Find.TickManager.DebugSetTicksGame(Math.Max(10000,tick));LastResearchCases();check(lastResearchFrames==3456&&lastTabCalls>0&&lastCanvasCalls>0&&lastTabAdapterSites.Count==4,"native research wrapper preserves header/overflow/inset rectangles, host/tab guards, tab-switch recheck and canvas return behavior");
                check(frames==lastResearchFrames,"all final UI comparisons preserve widget order/text/style and numeric rectangles");
            }
            finally
            {
                File.WriteAllText(Path.Combine(output,"native-last-ui.json"),JsonSerializer.Serialize(new{ResearchFrames=lastResearchFrames,Frames=frames,Submissions=widgets,Components=components,MaximumFloatError=maximumError,NonzeroDifferences=differences,CloseCalls=lastCloseCalls,Messages=lastMessages,TabDrawCalls=lastTabCalls,CanvasCalls=lastCanvasCalls,TabAdapterSites=lastTabAdapterSites.Count,Baseline="218fa730",ControlledWidgetsRejectionTabOverflowAndCanvas=true,RealSupportSessionRequestLogic=true,NoNaturalInputOrGpuClaim=true},new JsonSerializerOptions{WriteIndented=true}));
                active=lastUiActive=false;trace=null;clickButtons=false;clickText=null;lastResearchWindow=null;Find.TickManager.DebugSetTicksGame(tick);h.UnpatchAll(h.Id);
            }
        }
    }
}
