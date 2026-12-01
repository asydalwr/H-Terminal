namespace HTerminal.Engine;

public interface IVtActionHandler
{
    void Print(string graphemeOrChar);
    void Execute(byte controlCode);
    void CsiDispatch(ReadOnlySpan<int> parameters, ReadOnlySpan<byte> intermediates, byte privateMarker, char finalChar);
    void CsiDispatch(ReadOnlySpan<int> parameters, ReadOnlySpan<byte> separators, ReadOnlySpan<byte> intermediates, byte privateMarker, char finalChar)
        => CsiDispatch(parameters, intermediates, privateMarker, finalChar);
    void EscDispatch(ReadOnlySpan<byte> intermediates, char finalChar);
    void OscDispatch(string oscPayload);
}
