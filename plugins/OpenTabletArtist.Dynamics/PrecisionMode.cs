using System;
using System.Numerics;
using System.Threading;
using OpenTabletArtist.Domain;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Attributes;
using OpenTabletDriver.Plugin.Output;
using OpenTabletDriver.Plugin.Tablet;

namespace OpenTabletArtist.Dynamics;

/// <summary>V36 item 23: a button that turns precision mode on (Hold: while held; Toggle: press on, press again off). Several buttons with
/// different factors = several precision sizes. See <see cref="PrecisionMath"/>.</summary>
[PluginName("Tablet App for Mac - Precision mode")]
public class PrecisionModeBinding : IStateBinding
{
    [Property("Factor"), DefaultPropertyValue(PrecisionMath.DefaultFactor),
     ToolTip("How many times finer the pointer moves, 1.5 to 16 (4 = a quarter of the movement).")]
    public float Factor { set; get; } = PrecisionMath.DefaultFactor;

    [Property("How"), DefaultPropertyValue("Hold"), ToolTip("Hold: only while the button is held. Toggle: press to turn on, press again to turn off.")]
    public string How { set; get; } = "Hold";

    public void Press(TabletReference tablet, IDeviceReport report)
    {
        if (!PrecisionModeFilter.Installed)
            Log.Write("Precision mode", "The precision mode filter isn't in this profile; save the binding again in Tablet App for Mac.", LogLevel.Warning);
        if (PrecisionMath.IsToggle(How) && PrecisionModeState.Factor == Factor) PrecisionModeState.Off();
        else PrecisionModeState.On(Factor);
    }

    public void Release(TabletReference tablet, IDeviceReport report)
    {
        if (!PrecisionMath.IsToggle(How)) PrecisionModeState.Off();
    }

    public override string ToString() => $"Precision mode: x{Factor:0.#}, {How}";
}

public static class PrecisionModeState
{
    private static float _factor;   // 0 = off

    public static float Factor => Volatile.Read(ref _factor);
    public static bool IsOn => Factor > 0;

    internal static void On(float factor) => Volatile.Write(ref _factor, PrecisionMath.ClampFactor(factor));
    internal static void Off() => Volatile.Write(ref _factor, 0);
}

/// <summary>Moves the pen position closer to where precision mode was switched on (before the tablet area is mapped to the screen, so the
/// pointer moves N times more finely). Leaves every report alone while precision mode is off.</summary>
[PluginName("Tablet App for Mac - Precision mode filter")]
public class PrecisionModeFilter : IPositionedPipelineElement<IDeviceReport>
{
    private static long _constructed;
    public static bool Installed => Interlocked.Read(ref _constructed) != 0;

    public PrecisionModeFilter() => Interlocked.Exchange(ref _constructed, 1);

    public PipelinePosition Position => PipelinePosition.PreTransform;

    public event Action<IDeviceReport>? Emit;

    private Vector2? _anchor;
    private Vector2 _origin;
    private float _anchorFactor;
    private Vector2? _lastOut;

    public void Consume(IDeviceReport value)
    {
        var factor = PrecisionModeState.Factor;
        if (value is IAbsolutePositionReport pos)
        {
            if (factor <= 0) _anchor = null;
            else
            {
                // Switching on (or to another size) keeps the pointer where it is: the anchor is where the pointer was shown last.
                if (_anchor == null || _anchorFactor != factor) { _anchor = _lastOut ?? pos.Position; _origin = pos.Position; _anchorFactor = factor; }
                pos.Position = PrecisionMath.Apply(_anchor.Value, _origin, pos.Position, factor);
            }
            _lastOut = pos.Position;
        }
        Emit?.Invoke(value);
    }
}
