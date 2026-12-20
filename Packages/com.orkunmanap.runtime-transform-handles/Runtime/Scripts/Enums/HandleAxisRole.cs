namespace TransformHandles
{
    /// <summary>
    /// Semantic axis or plane role represented by a <see cref="HandleBase"/> control.
    /// </summary>
    public enum HandleAxisRole
    {
        /// <summary>No axis role assigned.</summary>
        None = 0,
        /// <summary>X axis.</summary>
        X = 1,
        /// <summary>Y axis.</summary>
        Y = 2,
        /// <summary>Z axis.</summary>
        Z = 3,
        /// <summary>XY plane.</summary>
        XY = 4,
        /// <summary>XZ plane.</summary>
        XZ = 5,
        /// <summary>YZ plane.</summary>
        YZ = 6,
        /// <summary>Uniform/global center control.</summary>
        Uniform = 7
    }
}
