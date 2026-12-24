// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Text;

namespace HTerminal.Engine;

/// <summary>
/// Streaming Paul Williams / VT500-series state machine parser.
/// Safe against fragmented TCP/ConPTY reads, multi-byte UTF-8 Arabic sequences split across reads,
/// ISO 8613-6 ':' SGR sub-parameters, and UTF-8 bytes inside OSC strings (including 0x9C continuation bytes).
/// </summary>
public sealed class VtParser
{
    private enum State : byte
    {
        Ground,
        Escape,
        EscapeIntermediate,
        CsiEntry,
        CsiParam,
        CsiIntermediate,
        CsiIgnore,
        OscString,
        SosPmApcString
    }

    private readonly IVtActionHandler _handler;
    private readonly Decoder _utf8Decoder = Encoding.UTF8.GetDecoder();
    private readonly char[] _charBuf = new char[8];

    private State _state = State.Ground;
    private readonly int[] _params = new int[24];
    private readonly byte[] _separators = new byte[24];
    private int _paramCount;
    private int _currentParam;
    private bool _hasCurrentParam;
    private byte _pendingSeparator = (byte)';';
    private byte _privateMarker;
    private readonly byte[] _intermediates = new byte[4];
    private int _intermediateCount;
    private readonly StringBuilder _oscBuffer = new(256);
    private bool _oscEscPending;
    private bool _oscOverflowed;
    private bool _dcsEscPending;
    private int _utf8ExpectedContinuation;

    public VtParser(IVtActionHandler handler)
    {
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
    }

    public void Feed(ReadOnlySpan<byte> data)
    {
        int i = 0;
        while (i < data.Length)
        {
            // Fast batch path for contiguous printable ASCII runs in Ground state
            if (_state == State.Ground && _utf8ExpectedContinuation == 0)
            {
                int asciiStart = i;
                while (i < data.Length && data[i] >= 0x20 && data[i] <= 0x7E)
                    i++;

                if (i > asciiStart)
                {
                    string batch = Encoding.ASCII.GetString(data.Slice(asciiStart, i - asciiStart));
                    _handler.Print(batch);
                    if (i >= data.Length)
                        break;
                }
            }

            ProcessByte(data[i]);
            i++;
        }
    }

    public void FeedText(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        Feed(Encoding.UTF8.GetBytes(text));
    }

    private void ProcessByte(byte b)
    {
        // Universal transitions (CAN 0x18, SUB 0x1A, ESC 0x1B)
        if (b == 0x18 || b == 0x1A)
        {
            ResetUtf8IfIncomplete();
            _state = State.Ground;
            _oscEscPending = false;
            _dcsEscPending = false;
            _handler.Execute(b);
            return;
        }

        if (b == 0x1B)
        {
            ResetUtf8IfIncomplete();
            if (_state == State.OscString)
            {
                _oscEscPending = true;
                return;
            }
            if (_state == State.SosPmApcString)
            {
                _dcsEscPending = true;
                return;
            }
            EnterEscape();
            return;
        }

        switch (_state)
        {
            case State.Ground:
                HandleGround(b);
                break;
            case State.Escape:
                HandleEscape(b);
                break;
            case State.EscapeIntermediate:
                HandleEscapeIntermediate(b);
                break;
            case State.CsiEntry:
                HandleCsiEntry(b);
                break;
            case State.CsiParam:
                HandleCsiParam(b);
                break;
            case State.CsiIntermediate:
                HandleCsiIntermediate(b);
                break;
            case State.CsiIgnore:
                if (b >= 0x40 && b <= 0x7E) _state = State.Ground;
                break;
            case State.OscString:
                HandleOscString(b);
                break;
            case State.SosPmApcString:
                HandleSosPmApcString(b);
                break;
        }
    }

    private void HandleGround(byte b)
    {
        if (b < 0x20 || b == 0x7F)
        {
            ResetUtf8IfIncomplete();
            if (b != 0x7F)
                _handler.Execute(b);
            return;
        }

        if (b < 0x80)
        {
            ResetUtf8IfIncomplete();
            _handler.Print(((char)b).ToString());
            return;
        }

        TrackUtf8LeadOrContinuation(b);
        ReadOnlySpan<byte> single = stackalloc byte[1] { b };
        int charsDecoded = _utf8Decoder.GetChars(single, _charBuf, flush: false);
        if (charsDecoded > 0)
        {
            _handler.Print(new string(_charBuf, 0, charsDecoded));
        }
    }

    private void EnterEscape()
    {
        _state = State.Escape;
        _intermediateCount = 0;
        _privateMarker = 0;
    }

    private void HandleEscape(byte b)
    {
        if (b < 0x20 || b == 0x7F)
        {
            if (b != 0x7F) _handler.Execute(b);
            return;
        }

        if (b >= 0x20 && b <= 0x2F)
        {
            CollectIntermediate(b);
            _state = State.EscapeIntermediate;
        }
        else if (b == (byte)'[')
        {
            ClearCsi();
            _state = State.CsiEntry;
        }
        else if (b == (byte)']')
        {
            _oscBuffer.Clear();
            _oscEscPending = false;
            _oscOverflowed = false;
            ResetUtf8IfIncomplete();
            _state = State.OscString;
        }
        else if (b is (byte)'P' or (byte)'X' or (byte)'^' or (byte)'_')
        {
            _dcsEscPending = false;
            ResetUtf8IfIncomplete();
            _state = State.SosPmApcString;
        }
        else if (b >= 0x30 && b <= 0x7E)
        {
            _handler.EscDispatch(_intermediates.AsSpan(0, _intermediateCount), (char)b);
            _state = State.Ground;
        }
        else
        {
            _state = State.Ground;
        }
    }

    private void HandleEscapeIntermediate(byte b)
    {
        if (b < 0x20 || b == 0x7F)
        {
            if (b != 0x7F) _handler.Execute(b);
        }
        else if (b >= 0x20 && b <= 0x2F)
        {
            CollectIntermediate(b);
        }
        else if (b >= 0x30 && b <= 0x7E)
        {
            _handler.EscDispatch(_intermediates.AsSpan(0, _intermediateCount), (char)b);
            _state = State.Ground;
        }
        else
        {
            _state = State.Ground;
        }
    }

    private void ClearCsi()
    {
        _paramCount = 0;
        _currentParam = 0;
        _hasCurrentParam = false;
        _pendingSeparator = (byte)';';
        _privateMarker = 0;
        _intermediateCount = 0;
    }

    private void HandleCsiEntry(byte b)
    {
        if (b < 0x20 || b == 0x7F)
        {
            if (b != 0x7F) _handler.Execute(b);
        }
        else if (b is >= 0x3C and <= 0x3F) // '<', '=', '>', '?'
        {
            _privateMarker = b;
            _state = State.CsiParam;
        }
        else if (b is >= (byte)'0' and <= (byte)'9')
        {
            _currentParam = b - '0';
            _hasCurrentParam = true;
            _state = State.CsiParam;
        }
        else if (b == (byte)';' || b == (byte)':')
        {
            PushParam(0, _pendingSeparator);
            _pendingSeparator = b;
            _state = State.CsiParam;
        }
        else if (b is >= 0x20 and <= 0x2F)
        {
            CollectIntermediate(b);
            _state = State.CsiIntermediate;
        }
        else if (b is >= 0x40 and <= 0x7E)
        {
            DispatchCsi((char)b);
            _state = State.Ground;
        }
        else
        {
            _state = State.CsiIgnore;
        }
    }

    private void HandleCsiParam(byte b)
    {
        if (b < 0x20 || b == 0x7F)
        {
            if (b != 0x7F) _handler.Execute(b);
        }
        else if (b is >= (byte)'0' and <= (byte)'9')
        {
            if (_currentParam < 100000)
                _currentParam = _currentParam * 10 + (b - '0');
            _hasCurrentParam = true;
        }
        else if (b == (byte)';' || b == (byte)':')
        {
            PushParam(_hasCurrentParam ? _currentParam : 0, _pendingSeparator);
            _pendingSeparator = b;
            _currentParam = 0;
            _hasCurrentParam = false;
        }
        else if (b is >= 0x20 and <= 0x2F)
        {
            CollectIntermediate(b);
            _state = State.CsiIntermediate;
        }
        else if (b is >= 0x40 and <= 0x7E)
        {
            if (_hasCurrentParam || _paramCount > 0)
                PushParam(_hasCurrentParam ? _currentParam : 0, _pendingSeparator);
            DispatchCsi((char)b);
            _state = State.Ground;
        }
        else
        {
            _state = State.CsiIgnore;
        }
    }

    private void HandleCsiIntermediate(byte b)
    {
        if (b < 0x20 || b == 0x7F)
        {
            if (b != 0x7F) _handler.Execute(b);
        }
        else if (b is >= 0x20 and <= 0x2F)
        {
            CollectIntermediate(b);
        }
        else if (b is >= 0x40 and <= 0x7E)
        {
            if (_hasCurrentParam || _paramCount > 0)
                PushParam(_hasCurrentParam ? _currentParam : 0, _pendingSeparator);
            DispatchCsi((char)b);
            _state = State.Ground;
        }
        else
        {
            _state = State.CsiIgnore;
        }
    }

    private void HandleOscString(byte b)
    {
        if (_oscEscPending)
        {
            _oscEscPending = false;
            if (b == (byte)'\\')
            {
                DispatchAndClearOsc();
                _state = State.Ground;
                return;
            }
            // Cancel incomplete OSC and process new ESC sequence
            _oscBuffer.Clear();
            _oscOverflowed = false;
            ResetUtf8IfIncomplete();
            EnterEscape();
            HandleEscape(b);
            return;
        }

        // Only treat 0x9C as ST if we are NOT inside a multi-byte UTF-8 sequence (e.g., U+061C = D8 9C)
        if (b == 0x07 || (b == 0x9C && _utf8ExpectedContinuation == 0))
        {
            DispatchAndClearOsc();
            _state = State.Ground;
            return;
        }

        if (_oscOverflowed)
            return;

        if (b < 0x80)
        {
            ResetUtf8IfIncomplete();
            // Filter C0 controls and DEL inside OSC payloads
            if (b < 0x20 || b == 0x7F)
                return;
            if (_oscBuffer.Length < 4096)
                _oscBuffer.Append((char)b);
            else
                _oscOverflowed = true;
        }
        else
        {
            TrackUtf8LeadOrContinuation(b);
            ReadOnlySpan<byte> single = stackalloc byte[1] { b };
            int chars = _utf8Decoder.GetChars(single, _charBuf, flush: false);
            if (chars > 0)
            {
                if (_oscBuffer.Length + chars <= 4096)
                    _oscBuffer.Append(_charBuf, 0, chars);
                else
                    _oscOverflowed = true;
            }
        }
    }

    private void HandleSosPmApcString(byte b)
    {
        if (_dcsEscPending)
        {
            _dcsEscPending = false;
            if (b == (byte)'\\')
            {
                _state = State.Ground;
                return;
            }
            EnterEscape();
            HandleEscape(b);
            return;
        }

        if (b >= 0x80)
        {
            bool wasMidUtf8 = _utf8ExpectedContinuation > 0;
            TrackUtf8LeadOrContinuation(b);
            if (b == 0x9C && !wasMidUtf8)
                _state = State.Ground;
        }
        else
        {
            _utf8ExpectedContinuation = 0;
        }
    }

    private void DispatchAndClearOsc()
    {
        ResetUtf8IfIncomplete();
        if (_oscOverflowed)
        {
            _oscBuffer.Clear();
            _oscOverflowed = false;
            return;
        }
        string payload = _oscBuffer.ToString();
        _oscBuffer.Clear();
        _handler.OscDispatch(payload);
    }

    private void TrackUtf8LeadOrContinuation(byte b)
    {
        if (b >= 0x80 && b <= 0xBF)
        {
            if (_utf8ExpectedContinuation > 0)
                _utf8ExpectedContinuation--;
        }
        else if (b >= 0xC2 && b <= 0xDF)
        {
            _utf8ExpectedContinuation = 1;
        }
        else if (b >= 0xE0 && b <= 0xEF)
        {
            _utf8ExpectedContinuation = 2;
        }
        else if (b >= 0xF0 && b <= 0xF4)
        {
            _utf8ExpectedContinuation = 3;
        }
        else
        {
            _utf8ExpectedContinuation = 0;
        }
    }

    private void ResetUtf8IfIncomplete()
    {
        if (_utf8ExpectedContinuation != 0)
        {
            _utf8ExpectedContinuation = 0;
            _utf8Decoder.Reset();
            if (_state == State.Ground)
                _handler.Print("\uFFFD");
        }
    }

    private void PushParam(int val, byte separator)
    {
        if (_paramCount < _params.Length)
        {
            _params[_paramCount] = val;
            _separators[_paramCount] = separator;
            _paramCount++;
        }
    }

    private void CollectIntermediate(byte b)
    {
        if (_intermediateCount < _intermediates.Length)
            _intermediates[_intermediateCount++] = b;
    }

    private void DispatchCsi(char finalChar)
    {
        _handler.CsiDispatch(
            _params.AsSpan(0, _paramCount),
            _separators.AsSpan(0, _paramCount),
            _intermediates.AsSpan(0, _intermediateCount),
            _privateMarker,
            finalChar);
    }
}
