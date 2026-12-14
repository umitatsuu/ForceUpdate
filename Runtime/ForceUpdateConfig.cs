using System;
using System.Globalization;
using UnityEngine;

namespace ForceUpdateKit
{
    /// <summary>
    /// Parsed remote config. Expected JSON (every field is optional):
    /// <code>
    /// {
    ///   "min_version_code": 5,
    ///   "min_version_code_android": 5,
    ///   "min_version_code_ios": 12,
    ///   "title": "...", "message": "...", "button": "...",
    ///   "store_url_android": "", "store_url_ios": "",
    ///   "enabled": true
    /// }
    /// </code>
    /// A bare number ("5") is also accepted as the minimum version code.
    /// </summary>
    public sealed class ForceUpdateConfig
    {
        /// <summary>Minimum version code for the current platform. 0 or less means "no minimum".</summary>
        public long MinVersionCode;

        public string Title;
        public string Message;
        public string ButtonText;
        public string StoreUrlAndroid;
        public string StoreUrlIos;

        [Serializable]
        private sealed class Dto
        {
            public long min_version_code;
            public long min_version_code_android;
            public long min_version_code_ios;
            public string title;
            public string message;
            public string button;
            public string store_url_android;
            public string store_url_ios;
            public bool enabled = true;
        }

        /// <summary>Returns false when the text is empty or not understood (caller should fail open).</summary>
        public static bool TryParse(string raw, out ForceUpdateConfig config, out string error)
        {
            config = null;
            error = null;

            if (string.IsNullOrWhiteSpace(raw))
            {
                error = "config is empty";
                return false;
            }

            raw = raw.Trim();

            if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long bare))
            {
                config = new ForceUpdateConfig { MinVersionCode = bare };
                return true;
            }

            if (!raw.StartsWith("{", StringComparison.Ordinal))
            {
                error = "config is not a JSON object";
                return false;
            }

            Dto dto;
            try
            {
                dto = JsonUtility.FromJson<Dto>(raw);
            }
            catch (Exception ex)
            {
                error = "config JSON is invalid: " + ex.Message;
                return false;
            }

            if (dto == null)
            {
                error = "config JSON is invalid";
                return false;
            }

            long platformMin = IsIosPlatform ? dto.min_version_code_ios : dto.min_version_code_android;

            config = new ForceUpdateConfig
            {
                MinVersionCode = !dto.enabled ? 0 : (platformMin > 0 ? platformMin : dto.min_version_code),
                Title = dto.title,
                Message = dto.message,
                ButtonText = dto.button,
                StoreUrlAndroid = dto.store_url_android,
                StoreUrlIos = dto.store_url_ios
            };
            return true;
        }

        internal static bool IsIosPlatform
        {
            get
            {
#if UNITY_IOS
                return true;
#else
                return false;
#endif
            }
        }
    }
}
