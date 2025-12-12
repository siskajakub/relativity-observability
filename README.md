# Relativity Observability
Relativity agent that feeds SQL database metrics.

# Install
## 1) Compile DLL
Make sure SQL user running Agent queries has `VIEW SERVER STATE` permissions.  
Usually the user is named `RelativityScriptLogin`.  
Below is example how to grant permissions to such user:
```sql
USE [master];
GRANT VIEW SERVER STATE TO [RelativityScriptLogin];


EXECUTE AS LOGIN = 'RelativityScriptLogin';
SELECT * FROM fn_my_permissions(NULL, 'SERVER');
REVERT;
```

## 2) Compile DLL
Download the source code and compile the code using Microsoft Visual Studio 2019.  
For more details on how to setup your development environemnt, please follow official [Relativity documentation](https://platform.relativity.com/10.3/index.htm#Relativity_Platform/Setting_up_your_development_environment.htm).  
You can also use precompiled DLL from the repository.

## 3) Upload DLL
Upload `RelativityObservability.dll` to Relativity Resource Files.

## 4) Create an Agent
Create an observability Agent with desired itnerval time.  
Agent internval will drive the frequency of metrics reporting, ideally do not set it lower than 5 seconds.

# Notes
Relativity Observability Agent was developed and tested in Relativity Server 2024.
