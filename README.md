# Receipt Extractor (C#)

โปรเจกต์นี้เป็น C# Console App สำหรับอ่านรูปใบเสร็จและดึงข้อมูลเป็น JSON ด้วย Vertex AI Gemini

## Requirements

- .NET 8 SDK
- Google Cloud service account key (JSON)
- สิทธิ์ `roles/aiplatform.user` สำหรับ service account

## Build

```powershell
dotnet build
```

## Check Environment

```powershell
.\check-env.ps1
```

หรือระบุไฟล์เอง:

```powershell
.\check-env.ps1 -ImagePath input/test2.jpg -CredentialsPath my-receipt-api-65cf36b6482b.json
```

## Run

```powershell
dotnet run -- --projectId=my-receipt-api --imagePath=input/test.jpg --credentialsPath=my-receipt-api-65cf36b6482b.json
```

หรือใช้สคริปต์ช่วยรัน:

```powershell
.\run.ps1 -ProjectId my-receipt-api -ImagePath input/test.jpg -CredentialsPath my-receipt-api-65cf36b6482b.json
```

Arguments ที่ต้องมี:
- `--projectId`
- `--imagePath`
- `--credentialsPath`

Optional:
- `--location` (default: `us-central1`)

## Output

- แอปจะสร้างไฟล์ `.txt` ในโฟลเดอร์ `./output`
- ชื่อไฟล์รูปแบบ: `<store_name>_<datetime>_<recieptNo>.txt`