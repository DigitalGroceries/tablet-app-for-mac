using System;
using System.Collections.Generic;
using System.Threading;
using OpenTabletDriver.Devices;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Devices;
using OpenTabletDriver.Plugin.Tablet;

namespace OpenTabletDriver
{
    public class InputDevice : DeviceReader<IDeviceReport>
    {
        private readonly uint _featureInitDelayMs;
        private const string DELAY_ATTRIBUTE_KEY_NAME = "FeatureInitDelayMs";

        public InputDevice(IDriver driver, IDeviceEndpoint device, TabletConfiguration configuration, DeviceIdentifier identifier)
            : base(device, driver.GetReportParser(identifier))
        {
            Endpoint = device;
            Configuration = configuration;
            Identifier = identifier;

            if (Configuration.Attributes?.TryGetValue(DELAY_ATTRIBUTE_KEY_NAME, out var delayStr) ?? false)
                if (!uint.TryParse(delayStr, out _featureInitDelayMs))
                    Log.Write("Device", $"Could not parse '{delayStr}' from attribute {DELAY_ATTRIBUTE_KEY_NAME}", LogLevel.Warning);

            Start();
        }

        /// <summary>
        /// The tablet configuration referring to this device.
        /// </summary>
        public TabletConfiguration Configuration { private set; get; }

        /// <summary>
        /// The device identifier used to detect this device.
        /// </summary>
        /// <value></value>
        public DeviceIdentifier Identifier { private set; get; }

        protected override bool Initialize()
        {
            if (!base.Initialize())
                return false;

            Log.Debug("Device", $"Initializing device '{Endpoint.FriendlyName}' {Endpoint.DevicePath}");
            Log.Debug("Device", $"Using report parser type '{Identifier.ReportParser}'");

            if (_featureInitDelayMs != 0)
                Log.Debug("Device", $"{DELAY_ATTRIBUTE_KEY_NAME} is set in tablet configuration, will sleep for {_featureInitDelayMs}ms between FeatureInitReports");

            foreach (byte index in Identifier.InitializationStrings ?? new List<byte>())
            {
                Endpoint.GetDeviceString(index);
                Log.Debug("Device", $"Initialized string index {index}");
            }

            foreach (var report in Identifier.FeatureInitReport ?? new List<byte[]>())
            {
                if (report.Length == 0)
                    continue;

                if (_featureInitDelayMs != 0)
                    Thread.Sleep((int)_featureInitDelayMs);
                SetFeatureChecked(report);
            }

            foreach (var report in Identifier.OutputInitReport ?? new List<byte[]>())
            {
                if (report.Length == 0)
                    continue;

                try
                {
                    ReportStream.Write(report);
                    Log.Debug("Device", "Set device output: " + BitConverter.ToString(report));
                }
                catch
                {
                    Log.Write("Device", "Failed to set device output: " + BitConverter.ToString(report), LogLevel.Warning);
                }
            }

            return true;
        }

        /// <summary>Tries a Wacom mode switch this many times, as the Linux Wacom driver does (WAC_MSG_RETRIES).</summary>
        internal const int ModeSwitchTries = 5;

        /// <summary>
        /// Tablet App for Mac (Version 33, TASKS #281): send one FeatureInitReport. For a Wacom tablet the switch into its own mode is
        /// read back and sent again until it took, at most <see cref="ModeSwitchTries"/> times, as the Linux Wacom driver does
        /// (drivers/hid/wacom_sys.c, wacom_set_device_mode: set report, get report, compare, retry), with growing pauses (0.1, 0.2, 0.4,
        /// 0.8 s) so a tablet that is still starting up gets time. Proven cause (the owner's Intuos4, 2 Dec 2026): unplugged and plugged
        /// back in, the driver found the tablet and sent 02-02 about 37 ms after macOS announced it, no error, and then no report came: the
        /// pen moved the Mac's cursor "extremely short and slow" (the tablet's own mouse mode) and no button or the ring answered until
        /// the driver was restarted. Any other tablet, or a feature that can't be read back, is sent once as before.
        /// </summary>
        private void SetFeatureChecked(byte[] report)
        {
            bool verify = Endpoint.VendorID == 0x056A && report.Length >= 2 && Endpoint.FeatureReportLength >= report.Length;
            SetFeatureChecked(report, verify, Endpoint.FeatureReportLength,
                r => ReportStream!.SetFeature(r), b => ReportStream!.GetFeature(b), Thread.Sleep,
                (m, warn) => { if (warn) Log.Write("Device", m, LogLevel.Warning); else Log.Debug("Device", m); });
        }

        /// <summary>The logic of <see cref="SetFeatureChecked(byte[])"/>, testable without a device. Returns how many times the
        /// feature was sent.</summary>
        internal static int SetFeatureChecked(byte[] report, bool verify, int featureLength, Action<byte[]> set, Action<byte[]> get,
            Action<int> sleep, Action<string, bool> log)
        {
            int tries = verify ? ModeSwitchTries : 1;
            for (int attempt = 1; attempt <= tries; attempt++)
            {
                try
                {
                    set(report);
                    log("Set device feature: " + BitConverter.ToString(report) + (attempt > 1 ? $" (try {attempt})" : ""), false);
                }
                catch
                {
                    log("Failed to set device feature: " + BitConverter.ToString(report), true);
                    if (attempt == tries) return attempt;
                    sleep(100 << (attempt - 1));
                    continue;
                }
                if (!verify) return attempt;
                var back = new byte[featureLength];
                back[0] = report[0];
                try { get(back); }
                catch
                {
                    log("Device feature " + report[0].ToString("X2") + " can't be read back; sent once.", false);
                    return attempt;
                }
                if (FeatureTook(report, back))
                {
                    if (attempt > 1) log($"Device feature {BitConverter.ToString(report)} took on try {attempt}.", true);
                    return attempt;
                }
                log($"Device feature {BitConverter.ToString(report)} did not take (read back {BitConverter.ToString(back, 0, report.Length)}); "
                    + (attempt < tries ? "sending it again." : "giving up."), true);
                if (attempt < tries) sleep(100 << (attempt - 1));
            }
            return tries;
        }

        /// <summary>True when the feature read back holds what was sent (report id and the bytes after it).</summary>
        internal static bool FeatureTook(byte[] sent, byte[] readBack)
        {
            if (readBack.Length < sent.Length) return false;
            for (int i = 0; i < sent.Length; i++)
                if (readBack[i] != sent[i]) return false;
            return true;
        }
    }
}
