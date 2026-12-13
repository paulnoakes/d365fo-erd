using System;
using Microsoft.Dynamics.Ax.Xpp;

namespace Waywo.Erd.D365
{
    internal static class Labels
    {
        /// <summary>Label text for an @File:Id token; the input unchanged when it is not a label or cannot be resolved.</summary>
        public static string Resolve(string text)
        {
            if (string.IsNullOrEmpty(text) || text[0] != '@')
            {
                return text;
            }

            try
            {
                var resolved = LabelHelper.GetLabel(text);
                return string.IsNullOrEmpty(resolved) ? text : resolved;
            }
            catch (Exception)
            {
                return text;
            }
        }
    }
}
