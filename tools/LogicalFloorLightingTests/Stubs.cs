using System.Runtime.CompilerServices;
using RimWorld;

namespace Verse
{
    [AttributeUsage(AttributeTargets.Class)] public sealed class StaticConstructorOnStartup : Attribute { }
    public static class ModsConfig
    {
        public static bool Active;
        public static bool IsActive(string id) => Active && id == "moont.dd.logicalfloors";
    }
    public static class Log
    {
        public static readonly List<string> Messages = new();
        public static readonly List<string> Warnings = new();
        public static void Message(string message) => Messages.Add(message);
        public static void Warning(string message) => Warnings.Add(message);
    }
    public class Thing
    {
        public string ThingID = "lamp";
        public Map Map;
        public CompGlower Glower;
        public CompPowerTrader Trader;
        public int OtherSignalReceivers;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public virtual void PostMapInit() => Glower.PostMapInit();
    }
    public class CompGlower
    {
        public Thing parent;
        public bool Lit;
        public int Updates;
        public Action BeforeUpdate;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void UpdateLit(Map map)
        {
            BeforeUpdate?.Invoke();
            if (map == null || !map.ManagersReady) throw new NullReferenceException("fixture incomplete lighting manager");
            Lit = parent.Trader.PowerOn;
            Updates++;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void PostMapInit() => RefreshGlower();
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void RefreshGlower() => UpdateLit(parent.Map);
    }
    public class Map
    {
        public int uniqueID;
        public PowerNetManager powerNetManager;
        public readonly List<Thing> Things = new();
        public bool ManagersReady;
        public bool Initialized;
        public Action BeforePower;
        public Exception ThrowAfterPower;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void FinalizeInit()
        {
            BeforePower?.Invoke();
            powerNetManager.UpdatePowerNetsAndConnections_First();
            if (ThrowAfterPower != null) throw ThrowAfterPower;
            ManagersReady = true;
            foreach (Thing thing in Things) thing.PostMapInit();
            Initialized = true;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void InvalidFinalize() => powerNetManager.UpdatePowerNetsAndConnections_First();
    }
}
namespace RimWorld
{
    public class CompPowerTrader
    {
        public Verse.Thing parent;
        public bool powerOnInt = true;
        public int Reconnects;
        public bool PowerOn
        {
            get => powerOnInt;
            set
            {
                powerOnInt = value;
                parent.OtherSignalReceivers++;
                parent.Glower.UpdateLit(parent.Map);
            }
        }
    }
    public class PowerNetManager
    {
        public Verse.Map map;
        public Action ReconnectHook;
        public int Runs;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void UpdatePowerNetsAndConnections_First() => LogicalFloors.FloorPowerUpdate.Run(this);
    }
}
namespace LogicalFloors
{
    public static class FloorPowerUpdate
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ConnectionsOnOwnFloor(PowerNetManager manager)
        {
            manager.Runs++;
            foreach (var thing in manager.map.Things)
            {
                thing.Trader.PowerOn = false;
                thing.Trader.Reconnects++;
            }
            manager.ReconnectHook?.Invoke();
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Run(PowerNetManager manager) => ConnectionsOnOwnFloor(manager);
    }
}
