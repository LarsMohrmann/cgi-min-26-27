namespace Engine.Deferred;

// How the HDR values (0 ... infinity) are brought into the range 0 ... 1 of the screen.
public enum ToneMappingOperator
{
    // color / (color + 1): simple, compresses the bright values strongly
    Reinhard,

    // 1 - exp(-color * exposure): the exposure decides which brightness ends up in the middle
    Exposure,

    // filmic curve (approximation of the ACES curve used for films): more contrast and saturated colors
    Aces
}
