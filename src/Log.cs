// TimeLight Bounce: logging helper.
// Copyright (C) 2026 TimeLight contributors
// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace TimeLightBounce
{
    internal static class Log
    {
        public static string Prefix = "mod       timelight-bounce: ";

        public static void Bind(string modId)
        {
            if (!string.IsNullOrWhiteSpace(modId))
                Prefix = "mod       " + modId + ": ";
        }

        public static void Info(string msg) => Console.WriteLine(Prefix + msg);
        public static void Error(string msg) => Console.WriteLine(Prefix + "ERROR: " + msg);
    }
}
