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
        public void CrashApiHost_GetBaseUrl_ShouldDefaultToDatabaseSubdomain()
        {
            Assert.AreEqual("https://mydb.bugsplat.com", CrashApiHost.GetBaseUrl("mydb", null));
            Assert.AreEqual("https://mydb.bugsplat.com", CrashApiHost.GetBaseUrl("mydb", ""));
        }

        [Test]
        public void CrashApiHost_GetBaseUrl_ShouldHonorBugSplatSubdomainOverride()
        {
            Assert.AreEqual("http://mydb.bugsplat.com:8080", CrashApiHost.GetBaseUrl("mydb", "http://mydb.bugsplat.com:8080"));
        }

        [Test]
        public void CrashApiHost_GetBaseUrl_ShouldTrimTrailingSlashes()
        {
            Assert.AreEqual("http://mydb.bugsplat.com:8080", CrashApiHost.GetBaseUrl("mydb", "http://mydb.bugsplat.com:8080//"));
        }

        [Test]
        public void CrashApiHost_GetBaseUrl_ShouldAllowApexBugSplatHost()
        {
            Assert.AreEqual("https://bugsplat.com", CrashApiHost.GetBaseUrl("mydb", "https://bugsplat.com"));
        }

        [Test]
        public void CrashApiHost_GetBaseUrl_ShouldAcceptSchemeAndHostCaseInsensitively()
        {
            Assert.AreEqual("HTTPS://MyDb.BugSplat.com:443", CrashApiHost.GetBaseUrl("mydb", "HTTPS://MyDb.BugSplat.com:443"));
        }

        // SECURITY: a non-bugsplat.com host must be refused so crash reports can't be
        // redirected to an arbitrary destination through the environment.
        [TestCase("http://evil.com:8080")]
        [TestCase("http://evilbugsplat.com")]
        [TestCase("http://bugsplat.com.evil.com")]
        [TestCase("http://bugsplat.com.attacker.net/path")]
        [TestCase("http://evil.com/x.bugsplat.com")]
        [TestCase("http://evil.com?x=.bugsplat.com")]
        [TestCase("http://mydb.bugsplat.com@evil.com")]
        [TestCase("http://127.0.0.1:8080")]
        public void CrashApiHost_GetBaseUrl_ShouldRefuseNonBugSplatHosts(string value)
        {
            Assert.AreEqual("https://mydb.bugsplat.com", CrashApiHost.GetBaseUrl("mydb", value));
        }

        // A bugsplat.com host is not enough: the override has to be a base URL the API path
        // can be appended to, or every post would fail instead of falling back.
        [TestCase("bugsplat.com")]
        [TestCase("mydb.bugsplat.com:8080")]
        [TestCase("ftp://mydb.bugsplat.com")]
        [TestCase("file://mydb.bugsplat.com")]
        [TestCase("https://")]
        [TestCase("https://:8080")]
        [TestCase("http://mydb.bugsplat.com/api")]
        [TestCase("http://mydb.bugsplat.com?x=1")]
        [TestCase("http://mydb.bugsplat.com#frag")]
        [TestCase("http://user@mydb.bugsplat.com")]
        [TestCase("http://mydb.bugsplat.com:")]
        [TestCase("http://mydb.bugsplat.com:0")]
        [TestCase("http://mydb.bugsplat.com:65536")]
        [TestCase("http://mydb.bugsplat.com:80a")]
        [TestCase("http://mydb bugsplat.com")]
        [TestCase(" http://mydb.bugsplat.com")]
        public void CrashApiHost_GetBaseUrl_ShouldRefuseMalformedBaseUrls(string value)
        {
            Assert.AreEqual("https://mydb.bugsplat.com", CrashApiHost.GetBaseUrl("mydb", value));
        }
    }

    // Reads BUGSPLAT_HOST from the process environment, so it sets and clears the variable
    // around every test.
    [TestFixture]
    [NonParallelizable]
    public class CrashPostClientHostTest
    {
        const string database = "mydb";

        [SetUp]
        [TearDown]
        public void ClearBugSplatHost()
        {
            Environment.SetEnvironmentVariable(CrashApiHost.EnvironmentVariableName, null);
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
        public async Task CrashPostClient_PostException_ShouldHonorBugSplatHost()
        {
            Environment.SetEnvironmentVariable(CrashApiHost.EnvironmentVariableName, "http://mydb.bugsplat.com:8080");

            var requests = await PostAndCaptureRequestUris();

            StringAssert.StartsWith("http://mydb.bugsplat.com:8080/api/getCrashUploadUrl?database=mydb&", requests[0]);
            Assert.AreEqual("http://mydb.bugsplat.com:8080/api/commitS3CrashUpload", requests[1]);
        }

        [Test]
        public async Task CrashPostClient_PostException_ShouldIgnoreRefusedBugSplatHost()
        {
            Environment.SetEnvironmentVariable(CrashApiHost.EnvironmentVariableName, "http://evil.com:8080");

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
