using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ErlikBorcu.Client.Net;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ErlikBorcu.ClientNet.Tests
{
    /// <summary>
    /// İstemci modelleri sunucunun gerçek yanıtıyla alan alan örtüşüyor mu: model bilmediği alana rastlarsa katı okuma kırılır
    /// (sunucu yeni alan ekledi, istemci modeli eski), modelin fazladan alanı varsa yeniden yazılan JSON'un alan kümesi
    /// farklı çıkar (modelde sunucunun göndermediği alan var). Dizi sırası ve değerler değil, alan yolları karşılaştırılır.
    /// </summary>
    public static class Contract
    {
        private static readonly Regex Index = new Regex(@"\[\d+\]");

        public static T Matches<T>(JToken server)
            where T : class
        {
            Assert.NotNull(server);
            var text = server.ToString(Formatting.None);
            var typed = JsonConvert.DeserializeObject<T>(text, ErlikJson.Strict);
            Assert.NotNull(typed);
            var rewritten = JToken.Parse(JsonConvert.SerializeObject(typed, ErlikJson.Settings));

            var serverPaths = Paths(server);
            var modelPaths = Paths(rewritten);
            Assert.True(serverPaths.SetEquals(modelPaths),
                typeof(T).Name + ": yalnızca sunucuda " + string.Join(", ", serverPaths.Except(modelPaths)) + " · yalnızca modelde " +
                string.Join(", ", modelPaths.Except(serverPaths)));
            Assert.Empty(PrivacyGuard.Violations(server));
            return typed;
        }

        private static HashSet<string> Paths(JToken token) =>
            new HashSet<string>(((JContainer)token).Descendants().OfType<JProperty>().Select(p => Index.Replace(p.Path, "[]")));
    }
}
