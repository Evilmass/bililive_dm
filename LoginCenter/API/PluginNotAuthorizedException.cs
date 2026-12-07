using System;

namespace LoginCenter.API
{
    public class PluginNotAuthorizedException : Exception
    {
        public PluginNotAuthorizedException()
        {
        }

        public PluginNotAuthorizedException(string message)
            : base(message)
        {
        }

        public PluginNotAuthorizedException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
