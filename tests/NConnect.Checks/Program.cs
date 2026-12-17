using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NConnect.Api.Data;
using NConnect.Api.Data.Entities;
using NConnect.Api.Functions;
using NConnect.Api.Security;
using NConnect.Api.Storage;
using NConnect.Shared.DTOs;
using NConnect.Shared.Enums;

var checks=0;
IdentityChecks.Run(Check);
void Check(bool value,string name){if(!value)throw new Exception("FAILED: "+name);checks++;Console.WriteLine("PASS "+name);}
Check(MediaFunctions.ValidFile("resume","application/pdf",Encoding.ASCII.GetBytes("%PDF-1.4\nexample")),"PDF accepted");
Check(!MediaFunctions.ValidFile("resume","application/pdf",Encoding.ASCII.GetBytes("<script>bad</script>")),"Spoofed PDF rejected");
Check(!MediaFunctions.ValidFile("resume","application/pdf",new byte[2097153]),"Oversized resume rejected");
Check(MediaFunctions.ValidFile("photo","image/jpeg",new byte[]{255,216,255,0}),"JPEG signature accepted");
Check(!MediaFunctions.ValidFile("photo","image/svg+xml",Encoding.UTF8.GetBytes("<svg onload='x'/ >")),"Active-content photo rejected");
var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"B2:Environment","Development"},{"B2:KeyId","test-id"},{"B2:ApplicationKey","test-key"},{"B2:BucketId","private-bucket"},{"B2:FreeCapsConfirmed","true"}}).Build();
var handler=new FakeB2();var store=new B2Storage(config,new HttpClient(handler));
var upload=await store.Upload(Guid.NewGuid(),"resume","application/pdf",Encoding.ASCII.GetBytes("%PDF-test"));
Check(upload.Id=="file-id"&&handler.UploadChecked,"Private B2 upload and checksum protocol");
Check(Encoding.ASCII.GetString(await store.Download(upload.Id,9))=="%PDF-test","Authenticated B2 download");
await store.Delete(upload.Id,upload.Name);Check(handler.Deleted,"Exact B2 file version deletion");
Check(!new B2Storage(new ConfigurationBuilder().Build(),new HttpClient(handler)).Enabled,"Storage disabled without credentials/cap confirmation");
handler.Untrusted=true;
try{await store.Upload(Guid.NewGuid(),"resume","application/pdf",[1,2,3]);throw new Exception("Unexpected storage host accepted");}catch(HttpRequestException){Check(true,"Untrusted provider endpoint rejected");}

try { _=new JwtTokenService(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"WEBSITE_SITE_NAME","test-production-host"}}).Build()); throw new Exception("Production accepted development signing key"); }
catch(InvalidOperationException){Check(true,"Production rejects missing signing secret");}
var productionJwt=new JwtTokenService(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"WEBSITE_SITE_NAME","test-production-host"},{"Jwt:Secret","unique-production-test-key-of-at-least-32-characters"}}).Build());
Check(productionJwt.GenerateToken(new User()).Length>0,"Production accepts configured signing secret");
// Isolated SQL database and separate Functions port; no existing app data or B2 calls.
var root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../"));
var dbName="NConnectChecks_"+Guid.NewGuid().ToString("N");
var connection=$"Server=(localdb)\\mssqllocaldb;Database={dbName};Trusted_Connection=True;TrustServerCertificate=True";
var opts=new DbContextOptionsBuilder<NConnectDbContext>().UseSqlServer(connection).Options;
Process? host=null;Task<string>? stdout=null,stderr=null;
try{
 await using(var db=new NConnectDbContext(opts)){
  await db.Database.MigrateAsync();
  var owner=new User{FullName="Recruiter",Email="recruiter@checks.invalid",IsAdmin=true,Location="India",ProfessionalHeadline="Recruiter",Skills="Hiring"};var applicant=new User{FullName="Applicant",Email="applicant@checks.invalid"};var outsider=new User{FullName="Other recruiter",Email="other@checks.invalid"};
  var media=new StoredMedia{UserId=applicant.UserId,Kind="resume",ContentType="application/pdf",Size=9,FileName="resume.pdf",B2FileId="fake-private-file"};applicant.ResumeId=media.Id;
  db.Add(new User{FullName="Legacy user",Email="Legacy@Checks.Invalid",PasswordHash=PasswordService.Hash("RegistrationCheck!2027"),RegistrationSource="Existing"});
  db.AddRange(owner,applicant,outsider,media);await db.SaveChangesAsync();
  var job=new JobOpening{UserId=owner.UserId,JobTitle="Check engineer",CompanyName="Checks",Location="India",RequiredSkills="C#"};db.Add(job);await db.SaveChangesAsync();
  var jwt=new JwtTokenService(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"Jwt:Secret","isolated-test-secret-for-career-checks-only"}}).Build());
  HttpClient Client(User? u){var c=new HttpClient(new BufferedRequests()){BaseAddress=new Uri("http://localhost:7073/api/")};if(u is not null)c.DefaultRequestHeaders.Add("X-NConnect-Authorization","Bearer "+jwt.GenerateToken(u));return c;}
  var func=Environment.GetEnvironmentVariable("NCONNECT_FUNC_PATH")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AzureFunctionsTools/Releases/4.134.0/cli_x64/func.exe");
  var start=new ProcessStartInfo(func){WorkingDirectory=Path.Combine(root,"src/NConnect.Api/bin/Debug/net8.0"),UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
  start.ArgumentList.Add("start");start.ArgumentList.Add("--port");start.ArgumentList.Add("7073");start.ArgumentList.Add("--no-build");
  start.Environment["Authentication__AllowLocalPasswordLogin"]="true";
  start.Environment["App__Environment"]="Development";
  start.Environment["ConnectionStrings__DefaultConnection"]=connection;start.Environment["Jwt__Secret"]="isolated-test-secret-for-career-checks-only";start.Environment["B2__FreeCapsConfirmed"]="false";
  host=Process.Start(start)!;stdout=host.StandardOutput.ReadToEndAsync();stderr=host.StandardError.ReadToEndAsync();
  using var ownerHttp=Client(owner);using var appHttp=Client(applicant);using var outsiderHttp=Client(outsider);using var anonymous=Client(null);
  var ready=false;for(var attempt=0;attempt<45;attempt++){try{using var r=await ownerHttp.GetAsync("careers/jobs");if(r.IsSuccessStatusCode){ready=true;break;}}catch(HttpRequestException){}await Task.Delay(500);}
  if(!ready)throw new Exception("Test API did not start; inspect isolated host startup.");
  // The retired field is absent from the form and must not block create/update.
  var jobRequest=new {JobTitle="Optional instructions check",CompanyName="Checks",Description="Test description",RequiredSkills="C#",ExperienceRequired="3 years",Location="India"};
  using(var created=await ownerHttp.PostAsJsonAsync("jobs",jobRequest)){
   Check(created.StatusCode==HttpStatusCode.Created,"Job can be published with application instructions omitted");
   var createdId=(await created.Content.ReadFromJsonAsync<JobOpeningDto>())!.JobId;
   Check((await ownerHttp.GetFromJsonAsync<JobOpeningDto>($"jobs/{createdId}"))!.ApplicationInstructions=="","Omitted instructions stored safely as empty text");
   await db.JobOpenings.Where(j=>j.JobId==createdId).ExecuteUpdateAsync(x=>x.SetProperty(j=>j.ApplicationInstructions,"Historical instructions"));
   using var updated=await ownerHttp.PutAsJsonAsync($"jobs/{createdId}",jobRequest);
   Check(updated.StatusCode==HttpStatusCode.NoContent,"Job can be edited with application instructions omitted");
   Check((await ownerHttp.GetFromJsonAsync<JobOpeningDto>($"jobs/{createdId}"))!.ApplicationInstructions=="Historical instructions","Editing without retired field preserves stored historical instructions");
   using var oversized=await ownerHttp.PostAsJsonAsync("jobs",new {jobRequest.JobTitle,jobRequest.CompanyName,jobRequest.Description,jobRequest.RequiredSkills,jobRequest.ExperienceRequired,jobRequest.Location,ApplicationInstructions=new string('x',1001)});
   Check(oversized.StatusCode==HttpStatusCode.BadRequest,"Legacy instructions retain maximum length validation");
   using var invalid=await ownerHttp.PostAsJsonAsync("jobs",new {JobTitle="",jobRequest.CompanyName,jobRequest.Description,jobRequest.RequiredSkills,jobRequest.ExperienceRequired,jobRequest.Location});
   Check(invalid.StatusCode==HttpStatusCode.BadRequest,"Visible required job fields remain validated");
   await ownerHttp.DeleteAsync($"jobs/{createdId}");
  }
  Check((await anonymous.GetAsync("careers/jobs")).StatusCode==HttpStatusCode.Unauthorized,"Jobs require authentication");
  Check((await outsiderHttp.GetFromJsonAsync<List<CareerJobDto>>("careers/jobs?mine=true"))!.Count==0,"Hiring excludes other owners");
  using(var response=await appHttp.PutAsJsonAsync($"careers/jobs/{job.JobId}/status",new JobStatusRequest(false))){Console.WriteLine("Status response: "+(int)response.StatusCode+" "+await response.Content.ReadAsStringAsync());Check(response.StatusCode==HttpStatusCode.NotFound,"Other users cannot close jobs");}
  Check((await appHttp.GetAsync($"careers/jobs/{job.JobId}/applicants")).StatusCode==HttpStatusCode.NotFound,"Applicant list is owner-only");
  Check((await appHttp.GetAsync($"media/{media.Id}")).StatusCode==HttpStatusCode.ServiceUnavailable,"Unconfigured storage never contacts B2");
  Check((await outsiderHttp.GetAsync($"media/{media.Id}")).StatusCode==HttpStatusCode.NotFound,"Private resume inaccessible to unrelated recruiter");
  Check((await appHttp.PostAsync($"careers/jobs/{job.JobId}/application",null)).IsSuccessStatusCode,"Apply with submitted resume");
  Check((await appHttp.PostAsync($"careers/jobs/{job.JobId}/application",null)).IsSuccessStatusCode,"Duplicate apply is idempotent");
  var apps=await ownerHttp.GetFromJsonAsync<List<ApplicantDto>>($"careers/jobs/{job.JobId}/applicants");Check(apps!.Count==1&&apps[0].ResumeId==media.Id,"Recruiter receives one applicant and resume snapshot");
  Check((await ownerHttp.PutAsJsonAsync($"careers/jobs/{job.JobId}/applicants/{applicant.UserId}/note",new ApplicantNoteRequest{Note="Private feedback"})).IsSuccessStatusCode,"Recruiter note saved");
  Check((await appHttp.PutAsJsonAsync($"careers/jobs/{job.JobId}/state",new JobStateRequest{Note="My private note",Color="teal"})).IsSuccessStatusCode,"Personal note/color persisted");
  var ownerView=await ownerHttp.GetFromJsonAsync<List<CareerJobDto>>("careers/jobs");Check(ownerView![0].Note==""&&ownerView[0].Color=="default","Personal notes/colors hidden from recruiter");
  Check((await appHttp.PutAsJsonAsync($"careers/jobs/{job.JobId}/state",new JobStateRequest{Color="url(bad)"})).StatusCode==HttpStatusCode.BadRequest,"Unknown card colors rejected");
  await appHttp.DeleteAsync($"careers/jobs/{job.JobId}/application");Check((await ownerHttp.GetFromJsonAsync<List<ApplicantDto>>($"careers/jobs/{job.JobId}/applicants"))!.Count==0,"Cancel refresh removes applicant");
  Check((await ownerHttp.GetAsync($"media/{media.Id}")).StatusCode==HttpStatusCode.NotFound,"Cancellation revokes resume access");
  await ownerHttp.PutAsJsonAsync($"careers/jobs/{job.JobId}/status",new JobStatusRequest(false));Check((await appHttp.PostAsync($"careers/jobs/{job.JobId}/application",null)).StatusCode==HttpStatusCode.Conflict,"Closed jobs reject applications");
  await ownerHttp.PutAsJsonAsync($"careers/jobs/{job.JobId}/status",new JobStatusRequest(true));await appHttp.PostAsync($"careers/jobs/{job.JobId}/application",null);
  apps=await ownerHttp.GetFromJsonAsync<List<ApplicantDto>>($"careers/jobs/{job.JobId}/applicants");Check(apps![0].Note=="Private feedback","Reapplication preserves recruiter note");
  await db.Users.Where(u=>u.UserId==applicant.UserId).ExecuteUpdateAsync(x=>x.SetProperty(u=>u.ResumeId,(Guid?)null));
  await appHttp.DeleteAsync($"careers/jobs/{job.JobId}/application");Check((await appHttp.PostAsync($"careers/jobs/{job.JobId}/application",null)).StatusCode==HttpStatusCode.PreconditionFailed,"Application requires uploaded resume");
  await AdminChecks.Run(anonymous,ownerHttp,appHttp,db,Client,jwt,Check);
  // Exercise shared budget with real SQL locks and concurrent reservations, without B2 traffic.
  await db.StorageBudgets.Where(b=>b.Id==1).ExecuteUpdateAsync(x=>x.SetProperty(b=>b.UploadedBytes,MediaFunctions.UploadBudget-10));
  async Task<bool> Reserve(){await using var context=new NConnectDbContext(opts);var functions=new MediaFunctions(context,jwt,store);var method=typeof(MediaFunctions).GetMethod("Reserve",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!;return await (Task<bool>)method.Invoke(functions,new object[]{10L,true})!;}
  var reservations=await Task.WhenAll(Reserve(),Reserve());Check(reservations.Count(x=>x)==1,"Concurrent upload reservations cannot overspend shared budget");
 }
 Console.WriteLine($"All {checks} checks passed.");
}finally{
 if(host is not null&&!host.HasExited){host.Kill(entireProcessTree:true);await host.WaitForExitAsync();}host?.Dispose();if(stdout is not null){Directory.CreateDirectory(Path.Combine(root,".local"));await File.WriteAllTextAsync(Path.Combine(root,".local/career-checks-host.log"),await stdout+(stderr is null?"":await stderr));}
 // Only the uniquely named database created above can be removed.
 if(!dbName.StartsWith("NConnectChecks_")||dbName.Length!=47)throw new Exception("Unexpected test database name");
 await using var cleanup=new NConnectDbContext(opts);await cleanup.Database.EnsureDeletedAsync();
}
sealed class FakeB2:HttpMessageHandler{
 public bool UploadChecked,Deleted,Untrusted;
 protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r,CancellationToken token){
  object data;
  if(r.RequestUri!.AbsolutePath.EndsWith("b2_authorize_account"))data=new{apiUrl="https://api001.backblazeb2.com",downloadUrl="https://f001.backblazeb2.com",authorizationToken="private-token",accountId="test-account"};
  else if(r.RequestUri.AbsolutePath.EndsWith("b2_list_buckets"))data=new{buckets=new[]{new{bucketId="private-bucket",bucketType="allPrivate"}}};
  else if(r.RequestUri.AbsolutePath.EndsWith("b2_get_upload_url"))data=new{uploadUrl=Untrusted?"https://evil.invalid/upload":"https://pod.backblaze.com/upload",authorizationToken="upload-token"};
  else if(r.RequestUri.AbsolutePath=="/upload"){UploadChecked=r.Headers.Contains("X-Bz-Content-Sha1")&&r.Headers.GetValues("Authorization").Single()=="upload-token"&&(await r.Content!.ReadAsByteArrayAsync(token)).Length==9;data=new{fileId="file-id"};}
  else if(r.RequestUri.AbsolutePath.EndsWith("b2_download_file_by_id")){if(r.Headers.GetValues("Authorization").Single()!="private-token")throw new Exception("Missing download authorization");return new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-test"))};}
  else if(r.RequestUri.AbsolutePath.EndsWith("b2_delete_file_version")){Deleted=true;data=new{fileId="file-id"};}
  else throw new Exception("Unexpected B2 call");
  return new HttpResponseMessage(HttpStatusCode.OK){Content=JsonContent.Create(data)};
 }
}



sealed class BufferedRequests : DelegatingHandler { public BufferedRequests():base(new HttpClientHandler()){} protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){if(request.Content is not null)await request.Content.LoadIntoBufferAsync();return await base.SendAsync(request,token);} }
