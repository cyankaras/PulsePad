using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace PulsePad
{
    /// <summary>Owns the single polling thread, the engine and the OS output sink.</summary>
    public sealed class MappingService : IDisposable
    {
        [DllImport("winmm.dll")]
        private static extern uint timeBeginPeriod(uint period);

        [DllImport("winmm.dll")]
        private static extern uint timeEndPeriod(uint period);

        private readonly ProfileStore store;
        private readonly IControllerBackend backend;
        private readonly MappingEngine engine;
        private readonly SendInputSink sink;
        private readonly object gate = new object();
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private Thread worker;
        private volatile bool running;
        private volatile bool enabled;
        private volatile bool timerRaised;
        private volatile PadSnapshot latest = new PadSnapshot();
        private volatile ControllerStatus status = new ControllerStatus { Connected = false, Slot = -1, BatteryPercent = -1 };
        private volatile string lastError;
        private int preferredSlot;
        private readonly Stopwatch clock = Stopwatch.StartNew();

        public MappingService(ProfileStore store)
            : this(store, new XInputBackend())
        {
        }

        public MappingService(ProfileStore store, IControllerBackend backend)
        {
            if (store == null) throw new ArgumentNullException("store");
            if (backend == null) throw new ArgumentNullException("backend");
            this.store = store;
            this.backend = backend;
            this.sink = new SendInputSink();
            this.engine = new MappingEngine(sink, store.ActiveProfile);
            this.preferredSlot = store.Data.Settings.ControllerSlot;
        }

        public bool IsRunning { get { return running; } }
        public bool IsEnabled { get { return enabled; } }
        public PadSnapshot Latest { get { return latest; } }
        public ControllerStatus Status { get { return status; } }
        public string LastError { get { return lastError; } }
        public uint FailedOutputCount { get { return sink.FailedCount; } }
        public string BackendName { get { return backend.Name; } }

        public void Start()
        {
            if (running) return;
            running = true;
            worker = new Thread(WorkerProc);
            worker.IsBackground = true;
            worker.Name = "PulsePad Mapping";
            worker.Priority = ThreadPriority.AboveNormal;
            worker.Start();
        }

        public void SetEnabled(bool value)
        {
            lastError = null;
            if (!running)
            {
                enabled = value;
                return;
            }
            lock (gate)
            {
                engine.SetEnabled(value);
                enabled = value;
                if (value && !timerRaised)
                {
                    try { if (timeBeginPeriod(1) == 0) timerRaised = true; } catch { }
                }
                else if (!value && timerRaised)
                {
                    try { timeEndPeriod(1); } catch { }
                    timerRaised = false;
                }
            }
            wake.Set();
        }

        /// <summary>Atomically swaps the engine to an immutable working copy of a profile.</summary>
        public void ApplyProfile(Profile profile)
        {
            lock (gate)
            {
                engine.SetProfile(profile);
                preferredSlot = store.Data.Settings.ControllerSlot;
            }
            wake.Set();
        }

        public void ReleaseOutputs()
        {
            lock (gate) { engine.ReleaseAll(); }
            wake.Set();
        }

        private void WorkerProc()
        {
            int lastSlot = -2;
            int lastBattery = -2;
            long lastBatteryCheck = 0;
            bool wasConnected = false;
            try
            {
                while (running)
                {
                    int slot;
                    PadSnapshot snap;
                    int battery;
                    bool got;
                    try { got = backend.Poll(preferredSlot, out slot, out snap, out battery); }
                    catch (Exception ex)
                    {
                        got = false; slot = -1; snap = null; battery = -1;
                        lastError = "读取手柄失败：" + ex.Message;
                    }
                    long now = clock.ElapsedMilliseconds;
                    if (got)
                    {
                        latest = snap;
                        if (!wasConnected || slot != lastSlot || now - lastBatteryCheck >= 5000)
                        {
                            status = new ControllerStatus { Connected = true, Slot = slot, BatteryPercent = battery, Backend = backend.Name, State = snap };
                            lastSlot = slot;
                            lastBattery = battery;
                            lastBatteryCheck = now;
                        }
                        wasConnected = true;
                    }
                    else
                    {
                        latest = new PadSnapshot();
                        if (wasConnected || lastSlot != -2)
                        {
                            status = new ControllerStatus { Connected = false, Slot = -1, BatteryPercent = -1, Backend = backend.Name, State = latest };
                            lastSlot = -2;
                            wasConnected = false;
                        }
                    }
                    lock (gate)
                    {
                        if (!running) break;
                        try { engine.Step(got ? snap : new PadSnapshot(), now); }
                        catch (Exception ex)
                        {
                            engine.SetEnabled(false);
                            enabled = false;
                            lastError = "映射引擎已停止：" + ex.Message;
                            try { timeEndPeriod(1); } catch { }
                            timerRaised = false;
                        }
                    }
                    if (got && enabled) wake.WaitOne(4);
                    else if (!enabled) wake.WaitOne(120);
                    else wake.WaitOne(40);
                }
            }
            finally
            {
                lock (gate)
                {
                    try { engine.SetEnabled(false); } catch { }
                    enabled = false;
                    if (timerRaised)
                    {
                        try { timeEndPeriod(1); } catch { }
                        timerRaised = false;
                    }
                }
            }
        }

        public void Dispose()
        {
            if (!running) { wake.Dispose(); return; }
            running = false;
            wake.Set();
            Thread t = worker;
            if (t != null && t.IsAlive) t.Join(1500);
            lock (gate)
            {
                if (timerRaised) { try { timeEndPeriod(1); } catch { } timerRaised = false; }
                enabled = false;
            }
            try { backend.Dispose(); } catch { }
            wake.Dispose();
        }
    }
}
