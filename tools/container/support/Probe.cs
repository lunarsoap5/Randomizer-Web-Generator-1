using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

if (Environment.Version.Major != 10) throw new Exception("Expected .NET 10");
if (CultureInfo.GetCultureInfo("fr-FR").NumberFormat.NumberDecimalSeparator != ",")
    throw new Exception("Globalization unavailable");
var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
var date = new DateTimeOffset(2024, 7, 1, 12, 0, 0, TimeSpan.Zero);
if (TimeZoneInfo.ConvertTime(date, zone).Offset != TimeSpan.FromHours(-5))
    throw new Exception("Time zone data unavailable");
using var rsa = RSA.Create(2048);
var bytes = Encoding.UTF8.GetBytes("synthetic runtime probe");
var sig = rsa.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
if (!rsa.VerifyData(bytes, sig, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
    throw new Exception("Native crypto unavailable");
Console.WriteLine("PASS: live managed .NET 10, globalization, tzdata and crypto");
