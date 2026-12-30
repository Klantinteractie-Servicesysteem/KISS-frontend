# End to end tests
These tests are scheduled to run on Github Actions. An html report and the Playwright traces are uploaded as the `playwright-traces` artifact of each run. They are deliberately not published on Github Pages, because traces contain session cookies and headers.

## Run/debug the tests locally
1. In Visual Studio, right click the `Kiss.Bff.EndToEndTest` project and select `Manage user secrets`
1. Fill in the following values:
```jsonc
{
  "TestSettings": {
    "TEST_BASE_URL": "", // a valid base url for an environment where an instance of kiss is running
    "TEST_USERNAME": "", // a valid username to login to Azure Entra Id
    "TEST_PASSWORD": "", // a valid password to login to Azure Entra Id
    "TEST_TOTP_SECRET": "", // a secret to generate 2 Factor Authentication codes for Azure Entra Id
    "TEST_OPEN_KLANT_BASE_URL": "https://openklant.dev.kiss-demo.nl/klantinteracties/api/v1/", // the open klant api base url including domain + /klantinteracies/api/v1/
    "TEST_OPEN_KLANT_SECRET": "" the API secret for the open klant api
  
  }
}
```

### VAC fixture for Afdeling prefill

Scenario 4b uses a persistent VAC with the question
`This VAC has a property afdelingNaam with Upper Case N` and an
`afdelingNaam` of `Advies, support en kennis (ASK)`. The department must
also exist in the Afdelingen register. Provision the VAC in the test
environment and ensure the VAC sync has indexed it before running the test.
The test does not create or delete this shared fixture.