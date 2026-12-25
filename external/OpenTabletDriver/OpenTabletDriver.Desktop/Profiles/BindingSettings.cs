using System;
using System.Collections.Generic;
using System.Diagnostics;
using Newtonsoft.Json;
using OpenTabletDriver.Desktop.Binding;
using OpenTabletDriver.Desktop.Reflection;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Platform.Pointer;
using OpenTabletDriver.Plugin.Tablet;

namespace OpenTabletDriver.Desktop.Profiles
{
    public class BindingSettings : ViewModel
    {
        private float tP = 1, eP = 1;

        private PluginSettingStore? tipButton,
            eraserButton,
            mouseScrollUp,
            mouseScrollDown;

        private PluginSettingStoreCollection penButtons = new PluginSettingStoreCollection(),
            auxButtons = new PluginSettingStoreCollection(),
            mouseButtons = new PluginSettingStoreCollection();

        private List<WheelBindingSettings> wheelBindings = [];

        private bool disablePressure, disableTilt, disableRotation, enableDragBindings;
        private int tipDoubleClickDistance = OpenTabletDriver.Desktop.Interop.Input.DoubleClickState.DefaultMoveTolerance;
        private int? doubleClickFix;
        private PluginSettingStoreCollection? penButtonDoublePress;   // Tablet App for Mac #342
        private PluginSettingStoreCollection? penButtonTriplePress;   // Tablet App for Mac V36 item 79
        private PluginSettingStoreCollection? penButtonLongPress;     // Tablet App for Mac #342b

        [JsonProperty(nameof(TipActivationThreshold))]
        public float TipActivationThreshold
        {
            set => this.RaiseAndSetIfChanged(ref this.tP, value);
            get => this.tP;
        }

        [JsonProperty(nameof(TipButton))]
        public PluginSettingStore? TipButton
        {
            set => this.RaiseAndSetIfChanged(ref this.tipButton, value);
            get => this.tipButton;
        }

        [JsonProperty(nameof(EraserActivationThreshold))]
        public float EraserActivationThreshold
        {
            set => this.RaiseAndSetIfChanged(ref this.eP, value);
            get => this.eP;
        }

        [JsonProperty(nameof(EraserButton))]
        public PluginSettingStore? EraserButton
        {
            set => this.RaiseAndSetIfChanged(ref this.eraserButton, value);
            get => this.eraserButton;
        }

        [JsonProperty(nameof(PenButtons))]
        public PluginSettingStoreCollection PenButtons
        {
            set => this.RaiseAndSetIfChanged(ref this.penButtons, value);
            get => this.penButtons;
        }

        /// <summary>
        /// Tablet App for Mac (Version 35, TASKS #342): a second action for each pen button on a double press, at the
        /// same index as <see cref="PenButtons"/>; a null or empty store is Off. Null (the default, and every older
        /// file) means no pen button has one, and the list is then not written.
        /// </summary>
        [JsonProperty(nameof(PenButtonDoublePress), NullValueHandling = NullValueHandling.Ignore)]
        public PluginSettingStoreCollection? PenButtonDoublePress
        {
            set => this.RaiseAndSetIfChanged(ref this.penButtonDoublePress, value);
            get => this.penButtonDoublePress;
        }

        /// <summary>
        /// Tablet App for Mac (Version 36, item 79): a third action for each pen button on a triple press, at the
        /// same index as <see cref="PenButtons"/>. A store with Enable = false keeps the chosen action while Off.
        /// Null (the default, and every older file) means no pen button has one, and the list is then not written.
        /// </summary>
        [JsonProperty(nameof(PenButtonTriplePress), NullValueHandling = NullValueHandling.Ignore)]
        public PluginSettingStoreCollection? PenButtonTriplePress
        {
            set => this.RaiseAndSetIfChanged(ref this.penButtonTriplePress, value);
            get => this.penButtonTriplePress;
        }

        /// <summary>
        /// Tablet App for Mac (Version 35, TASKS #342b): a second action for each pen button on a long press, at the same
        /// index as <see cref="PenButtons"/>. A store with Enable = false keeps the chosen action while the switch is Off.
        /// Null (the default, and every older file) means no pen button has one, and the list is then not written.
        /// </summary>
        [JsonProperty(nameof(PenButtonLongPress), NullValueHandling = NullValueHandling.Ignore)]
        public PluginSettingStoreCollection? PenButtonLongPress
        {
            set => this.RaiseAndSetIfChanged(ref this.penButtonLongPress, value);
            get => this.penButtonLongPress;
        }

        [JsonProperty(nameof(AuxButtons))]
        public PluginSettingStoreCollection AuxButtons
        {
            set => this.RaiseAndSetIfChanged(ref this.auxButtons, value);
            get => this.auxButtons;
        }

        [JsonProperty(nameof(MouseButtons))]
        public PluginSettingStoreCollection MouseButtons
        {
            set => this.RaiseAndSetIfChanged(ref this.mouseButtons, value);
            get => this.mouseButtons;
        }

        [JsonProperty(nameof(MouseScrollUp))]
        public PluginSettingStore? MouseScrollUp
        {
            set => this.RaiseAndSetIfChanged(ref this.mouseScrollUp, value);
            get => this.mouseScrollUp;
        }

        [JsonProperty(nameof(MouseScrollDown))]
        public PluginSettingStore? MouseScrollDown
        {
            set => this.RaiseAndSetIfChanged(ref this.mouseScrollDown, value);
            get => this.mouseScrollDown;
        }

        [JsonProperty(nameof(WheelBindings))]
        public List<WheelBindingSettings> WheelBindings
        {
            set => this.RaiseAndSetIfChanged(ref this.wheelBindings, value);
            get => this.wheelBindings;
        }

        [JsonProperty(nameof(DisablePressure))]
        public bool DisablePressure
        {
            set => this.RaiseAndSetIfChanged(ref this.disablePressure, value);
            get => this.disablePressure;
        }

        [JsonProperty(nameof(DisableTilt))]
        public bool DisableTilt
        {
            set => this.RaiseAndSetIfChanged(ref this.disableTilt, value);
            get => this.disableTilt;
        }

        [JsonProperty(nameof(DisableRotation))]
        public bool DisableRotation
        {
            set => this.RaiseAndSetIfChanged(ref this.disableRotation, value);
            get => this.disableRotation;
        }

        [JsonProperty(nameof(EnableDragBindings))]
        public bool EnableDragBindings
        {
            set => this.RaiseAndSetIfChanged(ref this.enableDragBindings, value);
            get => this.enableDragBindings;
        }

        /// <summary>
        /// Fixed internal tip double-click COUNT tolerance in screen pixels (always 100).
        /// The Double Click Fix slider no longer writes this; see <see cref="DoubleClickFix"/>.
        /// </summary>
        [JsonProperty(nameof(TipDoubleClickDistance))]
        public int TipDoubleClickDistance
        {
            set => this.RaiseAndSetIfChanged(ref this.tipDoubleClickDistance, value);
            get => this.tipDoubleClickDistance;
        }

        /// <summary>
        /// Version 25 Double Click Fix UI 0..100: how far the tip may wobble during a click (0 = off,
        /// 50 = 1.0 mm, 100 = 2.0 mm). Null means an older file that only stored pixel
        /// <see cref="TipDoubleClickDistance"/> — treat as Default 50.
        /// </summary>
        [JsonProperty(nameof(DoubleClickFix), NullValueHandling = NullValueHandling.Ignore)]
        public int? DoubleClickFix
        {
            set => this.RaiseAndSetIfChanged(ref this.doubleClickFix, value);
            get => this.doubleClickFix;
        }

        public static BindingSettings GetDefaults(TabletSpecifications tabletSpecifications)
        {
            var bindingSettings = new BindingSettings
            {
                TipButton = new PluginSettingStore(
                    new AdaptiveBinding(PenAction.Tip)
                ),
                EraserButton = new PluginSettingStore(
                    new AdaptiveBinding(PenAction.Eraser)
                ),
                TipDoubleClickDistance = OpenTabletDriver.Desktop.Interop.Input.DoubleClickState.DefaultMoveTolerance,
                DoubleClickFix = OpenTabletDriver.Desktop.Interop.Input.ClickJitterGate.UiDefault,
                PenButtons = new PluginSettingStoreCollection(),
                AuxButtons = new PluginSettingStoreCollection(),
                MouseButtons = new PluginSettingStoreCollection(),
            };

            bindingSettings.AddPenButtons(tabletSpecifications);

            bindingSettings.MatchSpecifications(tabletSpecifications);

            bindingSettings.SetupWheelDefaults(tabletSpecifications);

            return bindingSettings;
        }

        public void MatchSpecifications(TabletSpecifications tabletSpecifications)
        {
            int penButtonCount = (int)tabletSpecifications.Pen.ButtonCount;
            int auxButtonCount = (int?)tabletSpecifications.AuxiliaryButtons?.ButtonCount ?? 0;
            int mouseButtonCount = (int?)tabletSpecifications.MouseButtons?.ButtonCount ?? 0;

            PenButtons = PenButtons.SetExpectedCount(penButtonCount);
            AuxButtons = AuxButtons.SetExpectedCount(auxButtonCount);
            MouseButtons = MouseButtons.SetExpectedCount(mouseButtonCount);

            MatchWheelSpecifications(tabletSpecifications);
        }

        private void MatchWheelSpecifications(TabletSpecifications tabletSpecifications)
        {
            int wheelCount = tabletSpecifications.Wheels?.Count ?? 0;
            int trimmed = 0;

            while (WheelBindings.Count > wheelCount)
            {
                trimmed++;
                WheelBindings.RemoveAt(WheelBindings.Count - 1);
            }

            for (int i = WheelBindings.Count; i < wheelCount; i++)
            {
                var wheelBindingSettings = new WheelBindingSettings();
                WheelBindings.Add(wheelBindingSettings);
            }

            for (int i = 0; i < wheelCount; i++)
            {
                var wheelBinding = WheelBindings[i];
                wheelBinding.StepSize = GetDegreesPerStep(tabletSpecifications, i);

                int buttonCountForWheel = (int)tabletSpecifications.Wheels![i].ButtonCount;
                wheelBinding.WheelButtons.SetExpectedCount(buttonCountForWheel);

                wheelBinding.ClockwiseActivationThreshold =
                    VerifyWheelActivationThreshold(wheelBinding.ClockwiseActivationThreshold);

                wheelBinding.CounterClockwiseActivationThreshold =
                    VerifyWheelActivationThreshold(wheelBinding.CounterClockwiseActivationThreshold);
            }

            if (trimmed > 0)
                Log.WriteNotify(nameof(BindingSettings), $"Too many wheels were configured. Trimmed the last {trimmed} wheel configuration(s) out.", LogLevel.Warning);

            Debug.Assert(WheelBindings.Count == wheelCount, "WheelBindings.Count != wheelCount");
        }

        /// <summary>TASKS #56: the default for pen button 2 is the app's Radial menu binding (a plugin type the
        /// app ships; no Menu setting means its default menu). The daemon only keeps the type's name.</summary>
        private static PluginSettingStore RadialMenuDefaultButton2() =>
            new PluginSettingStore("OpenTabletArtist.Dynamics.RadialMenuBinding",
                new System.Collections.ObjectModel.ObservableCollection<PluginSetting>()) { Enable = true };

        /// <summary>V29 #160 (Digital Groceries 20 Nov): the default for pen button 1 is the app's "click, hold for keyboard" binding: a quick press
        /// right-clicks when let go, holding it shows or hides the floating keyboard. No settings means its defaults (Right, 500 ms).</summary>
        private static PluginSettingStore HoldForKeyboardDefaultButton1() =>
            new PluginSettingStore("OpenTabletArtist.Dynamics.HoldForKeyboardBinding",
                new System.Collections.ObjectModel.ObservableCollection<PluginSetting>()) { Enable = true };

        private void AddPenButtons(TabletSpecifications tabletSpecifications)
        {
            uint buttonCount = tabletSpecifications.Pen.ButtonCount;
            if (buttonCount >= 1)
                PenButtons.Add(HoldForKeyboardDefaultButton1());   // V29 #160: pen button 1 starts as right click + hold for keyboard
            if (buttonCount >= 2)
                PenButtons.Add(RadialMenuDefaultButton2());   // TASKS #56: pen button 2 starts as the Radial menu
            if (buttonCount >= 3)
                PenButtons.Add(new PluginSettingStore(new AdaptiveBinding(PenAction.BarrelButton3)));
        }

        private void SetupWheelDefaults(TabletSpecifications tabletSpecifications)
        {
            if (tabletSpecifications.Wheels == null) return;

            Debug.Assert(WheelBindings.Count == tabletSpecifications.Wheels.Count);

            for (int i = 0; i < tabletSpecifications.Wheels.Count; i++)
            {
                var wheelBinding = WheelBindings[i];
                var wheelSpecification = tabletSpecifications.Wheels[i];

                if (wheelSpecification.StepCount == null)
                {
                    Log.Write(nameof(BindingSettings), "Unable to determine wheel step count");
                    continue;
                }

                wheelBinding.ClockwiseActivationThreshold =
                    wheelBinding.CounterClockwiseActivationThreshold = (float)(360d / wheelSpecification.StepCount);

                // TODO: Figure out good default settings for rotations
                // wheelBinding.ClockwiseRotation = new PluginSettingStore(new KeyBinding { Key = "PageDown" });
                // wheelBinding.CounterClockwiseRotation = new PluginSettingStore(new KeyBinding { Key = "PageUp" });
            }
        }

        private static double GetDegreesPerStep(TabletSpecifications spec, int wheelIndex)
        {
            ArgumentNullException.ThrowIfNull(spec);

            if (spec.Wheels != null && spec.Wheels.Count >= wheelIndex && spec.Wheels[wheelIndex].StepCount != null)
                return 360d / spec.Wheels[wheelIndex].StepCount!.Value;

            throw new InvalidOperationException("Provided TabletSpecifications does not define wheel step count for this wheel");
        }

        private static float VerifyWheelActivationThreshold(float threshold)
        {
            if (threshold > 0) return threshold;

            Log.Write(nameof(BindingSettings), $"Forcing invalid wheel threshold value '{threshold}' to 1");
            return 1;
        }
    }
}
