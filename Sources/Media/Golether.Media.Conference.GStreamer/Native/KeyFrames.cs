using System.Runtime.InteropServices;

namespace Golether.Media.Conference.GStreamer.Native;

/// <summary>
/// Requests of a key frame (<c>GstForceKeyUnit</c>): a decoder that lost a piece of the picture asks for one, and an
/// encoder makes its next frame a key frame when it gets one.
/// </summary>
internal static class KeyFrames
{
    /// <summary>
    /// The name of the structure of the request.
    /// </summary>
    private const string FORCE_KEY_UNIT = "GstForceKeyUnit";

    /// <summary>
    /// Sends a request of a key frame upstream from an element: from an appsink to the encoder in front of it, or from
    /// the end of a receiving chain to the depayloader and on to the sender.
    /// </summary>
    /// <param name="element">The element the request starts from.</param>
    /// <returns><see langword="true"/> when an element upstream took the request.</returns>
    public static bool Request(nint element)
    {
        var structure = Gst.StructureNewFromString($"{FORCE_KEY_UNIT}, all-headers=(boolean)true");
        if (structure == 0)
        {
            return false;
        }

        var request = Gst.EventNewCustom(Gst.EVENT_CUSTOM_UPSTREAM, structure);

        return request != 0 && Gst.ElementSendEvent(element, request) != 0;
    }

    /// <summary>
    /// Tells whether an event is a request of a key frame.
    /// </summary>
    /// <param name="instance">The event, or zero.</param>
    /// <returns><see langword="true"/> for a request of a key frame.</returns>
    public static bool IsRequest(nint instance)
    {
        var structure = instance == 0 ? 0 : Gst.EventGetStructure(instance);

        return structure != 0 && Marshal.PtrToStringUTF8(Gst.StructureGetName(structure)) == FORCE_KEY_UNIT;
    }
}
