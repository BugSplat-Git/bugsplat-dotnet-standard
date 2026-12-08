using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using BugSplatDotNetStandard;
using BugSplatDotNetStandard.Api;
using BugSplatDotNetStandard.Utils;
using Moq;
using Moq.Protected;
using NUnit.Framework;

namespace Tests
{
    [TestFixture]
    public class CrashApiHostTest
    {
        [Test]
        public void CrashApiHost_GetBaseUrl_ShouldDefaultToHttpsDatabaseSubdomain()
        {
            Assert.AreEqual("https://mydb.bugsplat.com", CrashApiHost.GetBaseUrl("mydb", null, null));
            Assert.AreEqual("https://mydb.bugsplat.com", CrashApiHost.GetBaseUrl("mydb", "", ""));
        }

        [Test]
        public void CrashApiHost_GetBaseUrl_ShouldHonorSchemeAndPort()
        {
            Assert.AreEqual("http://mydb.bugsplat.com:8080", CrashApiHost.GetBaseUrl("mydb", "http", "8080"));
        }

        [Test]
        public void CrashApiHost_GetBaseUrl_ShouldHonorSchemeOrPortAlone()
        {
            Assert.AreEqual("http://mydb.bugsplat.com", CrashApiHost.GetBaseUrl("mydb", "http", null));
            Assert.AreEqual("https://mydb.bugsplat.com:8443", CrashApiHost.GetBaseUrl("mydb", null, "8443"));
        }

        [TestCase("HTTP", "http")]
        [TestCase("Https", "https")]
        public void CrashApiHost_ParseScheme_ShouldAcceptAnyCaseAndLowercase(string value, string expected)
        {
            Assert.AreEqual(expected, CrashApiHost.ParseScheme(value));
        }

        [TestCase("1", 1)]
        [TestCase("65535", 65535)]
        [TestCase("08080", 8080)]
        public void CrashApiHost_ParsePort_ShouldAcceptPortsInRange(string value, int expected)
        {
            Assert.AreEqual(expected, CrashApiHost.ParsePort(value));
        }

        // SECURITY: the host always comes from the database. Values that try to smuggle a host,
        // path or userinfo through either variable are ignored on their own.
        [TestCase("ftp")]
        [TestCase("file")]
        [TestCase("http://evil.com")]
        [TestCase("https://evil.com:8080")]
        [TestCase(" http")]
        [TestCase("http ")]
        public void CrashApiHost_GetBaseUrl_ShouldIgnoreInvalidScheme(string scheme)
        {
            Assert.AreEqual("https://mydb.bugsplat.com:8080", CrashApiHost.GetBaseUrl("mydb", scheme, "8080"));
        }

        [TestCase("0")]
        [TestCase("65536")]
        [TestCase("100000")]
        [TestCase("-1")]
        [TestCase("+80")]
        [TestCase("80a")]
        [TestCase(" 80")]
        [TestCase("8080@evil.com")]
        [TestCase("8080/path")]
        [TestCase("\u0668\u0660")]
        public void CrashApiHost_GetBaseUrl_ShouldIgnoreInvalidPort(string port)
        {
            Assert.AreEqual("http://mydb.bugsplat.com", CrashApiHost.GetBaseUrl("mydb", "http", port));
        }
    }

    // Reads BUGSPLAT_SCHEME and BUGSPLAT_PORT from the process environment, so it sets and
    // clears them around every test.
    [TestFixture]
    [NonParallelizable]
    public class CrashPostClientHostTest
    {
        const string database = "mydb";

        [SetUp]
        [TearDown]
        public void ClearSchemeAndPort()
        {
            Environment.SetEnvironmentVariable(CrashApiHost.SchemeVariableName, null);
            Environment.SetEnvironmentVariable(CrashApiHost.PortVariableName, null);
        }

        [Test]
        public async Task CrashPostClient_PostException_ShouldTargetDatabaseSubdomainByDefault()
        {
            var requests = await PostAndCaptureRequestUris();

            Assert.AreEqual(2, requests.Count, "getCrashUploadUrl + commitS3CrashUpload");
            StringAssert.StartsWith("https://mydb.bugsplat.com/api/getCrashUploadUrl?", requests[0]);
            Assert.AreEqual("https://mydb.bugsplat.com/api/commitS3CrashUpload", requests[1]);
        }

        [Test]
        public async Task CrashPostClient_PostException_ShouldHonorSchemeAndPort()
        {
            Environment.SetEnvironmentVariable(CrashApiHost.SchemeVariableName, "http");
            Environment.SetEnvironmentVariable(CrashApiHost.PortVariableName, "8080");

            var requests = await PostAndCaptureRequestUris();

            StringAssert.StartsWith("http://mydb.bugsplat.com:8080/api/getCrashUploadUrl?database=mydb&", requests[0]);
            Assert.AreEqual("http://mydb.bugsplat.com:8080/api/commitS3CrashUpload", requests[1]);
        }

        [Test]
        public async Task CrashPostClient_PostException_ShouldIgnoreInvalidSchemeAndPort()
        {
            Environment.SetEnvironmentVariable(CrashApiHost.SchemeVariableName, "http://evil.com");
            Environment.SetEnvironmentVariable(CrashApiHost.PortVariableName, "8080@evil.com");

            var requests = await PostAndCaptureRequestUris();

            StringAssert.StartsWith("https://mydb.bugsplat.com/api/getCrashUploadUrl?", requests[0]);
            Assert.AreEqual("https://mydb.bugsplat.com/api/commitS3CrashUpload", requests[1]);
            Assert.That(requests, Has.None.Contains("evil.com"));
        }

        private static async Task<List<string>> PostAndCaptureRequestUris()
        {
            var requests = new List<string>();
            var handler = new Mock<HttpMessageHandler>();
            handler
                .Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.IsAny<HttpRequestMessage>(),
                    ItExpr.IsAny<CancellationToken>()
                )
                .ReturnsAsync((HttpRequestMessage request, CancellationToken token) =>
                {
                    requests.Add(request.RequestUri.ToString());
                    return new HttpResponseMessage
                    {
                        StatusCode = HttpStatusCode.OK,
                        Content = new StringContent("{ \"url\": \"https://fake.url.com\" }")
                    };
                });

            var bugsplat = new BugSplat(database, "TestApp", "1.0.0");
            using (var sut = new CrashPostClient(
                new FakeHttpClientFactory(new HttpClient(handler.Object)),
                FakeS3ClientFactory.CreateMockS3ClientFactory()
            ))
            {
                await sut.PostException(database, "TestApp", "1.0.0", "stack", ExceptionPostOptions.Create(bugsplat));
            }

            return requests;
        }
    }
}
