using System;
using System.Collections.Generic;

namespace OpenTabletDriver.Desktop.Interop.Input
{
    /// <summary>
    /// V36 item 47 (Reddit u/jhalmos; reproduced by the owner and Grok Bot 23 Dec 2026): in Messages a pen click on a reaction
    /// doesn't open the "who reacted" popup, though plain pen clicks work there. The owner, 23 Dec 2026: "can we hack this problem
    /// by telling the messages app that we use a mouse click when we do a pen click?". Over these apps the pen's mouse events
    /// carry no tablet data (no tablet subtype, pressure, tilt or proximity), exactly like a mouse. Drawing apps are not listed.
    /// </summary>
    public static class MacOSPlainClickApps
    {
        public static readonly IReadOnlyCollection<string> BundleIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "com.apple.MobileSMS",   // Messages
        };

        public static bool Contains(string? bundleId) => bundleId != null && ((HashSet<string>)BundleIds).Contains(bundleId);
    }
}
