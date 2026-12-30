namespace LabInstrument.Core;

/// <summary>Base class for everything that can go wrong while talking to the instrument.</summary>
public class InstrumentException : Exception
{
    public InstrumentException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

/// <summary>The port or socket could not be opened, or was lost.</summary>
public sealed class InstrumentConnectionException : InstrumentException
{
    public InstrumentConnectionException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

/// <summary>No matching reply arrived in time.</summary>
public sealed class InstrumentTimeoutException : InstrumentException
{
    public InstrumentTimeoutException(string message)
        : base(message)
    {
    }
}

/// <summary>A frame was malformed or its checksum was wrong.</summary>
public sealed class FrameException : InstrumentException
{
    public FrameException(string message)
        : base(message)
    {
    }
}

/// <summary>The frame was fine, but the reply is not what the command should return.</summary>
public sealed class UnexpectedReplyException : InstrumentException
{
    public UnexpectedReplyException(string message)
        : base(message)
    {
    }
}

/// <summary>The instrument answered with an ERR reply.</summary>
public sealed class InstrumentErrorException : InstrumentException
{
    public InstrumentErrorException(int code, string name)
        : base($"The instrument reported error {code} ({name}).")
    {
        Code = code;
    }

    public int Code { get; }
}

/// <summary>A plate run breaks a rule of the run file format.</summary>
public sealed class InvalidPlateRunException : Exception
{
    public InvalidPlateRunException(string message)
        : base(message)
    {
    }
}
