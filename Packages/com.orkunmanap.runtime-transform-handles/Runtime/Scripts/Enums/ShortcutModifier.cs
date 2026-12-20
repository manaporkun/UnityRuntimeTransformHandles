using System;

namespace TransformHandles
{
    /// <summary>
    /// Modifier keys that must be held while pressing a transform handle keyboard shortcut.
    /// Combine flags to require multiple modifiers simultaneously (for example, <c>Alt | Shift</c>).
    /// </summary>
    /// <remarks>
    /// For WCAG 2.2 SC 2.1.4 (Character Key Shortcuts) compliance, disable shortcuts via
    /// <see cref="TransformHandleManager.ShortcutsEnabled"/> or require a non-printable modifier
    /// (<see cref="Alt"/> or <see cref="Control"/>). <see cref="Shift"/> alone produces uppercase
    /// printable characters and does not satisfy SC 2.1.4 on its own, though it may be combined
    /// with <see cref="Alt"/> or <see cref="Control"/>.
    /// </remarks>
    [Flags]
    public enum ShortcutModifier
    {
        /// <summary>No modifier key required (default for backwards compatibility).</summary>
        None = 0,
        /// <summary>Left or Right Alt (Option on macOS) must be held. Recommended in WebGL to avoid browser Ctrl+W/R collisions.</summary>
        Alt = 1 << 0,
        /// <summary>Left or Right Control must be held.</summary>
        Control = 1 << 1,
        /// <summary>Left or Right Shift must be held. Does not satisfy WCAG 2.2 SC 2.1.4 on its own; combine with Alt or Control.</summary>
        Shift = 1 << 2
    }
}
