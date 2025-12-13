using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Threading.Tasks;
using kCura.Agent;
using Relativity.API;

namespace RelativityObservability
{
    [kCura.Agent.CustomAttributes.Name("Observability")]
    [System.Runtime.InteropServices.Guid("380db92b-5887-4308-a2e2-ecd451528941")]
    public class RelativityAgent : AgentBase
    {
        /*
         * Main Agent logics
         */
        public override void Execute()
        {
            ExecuteAsync().GetAwaiter().GetResult();
        }

        private async Task ExecuteAsync()
        {// Get logger
            IAPILog _logger = this.Helper.GetLoggerFactory().GetLogger().ForContext<RelativityAgent>();

            //Get a dbContext for the workspace database
            IDBContext workspaceDbContext = Helper.GetDBContext(-1); // Instance level

            // SQL Servers query
            string sql_query_servers = @"
                  SELECT 
                    MAX([ArtifactID]) AS [ArtifactID]
                FROM [EDDS].[eddsdbo].[Case]
                GROUP BY [ServerID];";

            // Get SQL Servers and its metrics
            List<Metrics> metricsList = new List<Metrics>();
            try
            {
                var dt = workspaceDbContext.ExecuteSqlStatementAsDataTable(sql_query_servers);

                var tasks = new List<Task<Metrics>>();
                foreach (DataRow row in dt.Rows)
                {
                    tasks.Add(GetMetricsAsync((int)row["ArtifactID"]));
                }

                var results = await Task.WhenAll(tasks);
                metricsList.AddRange(results.Where(m => m != null));

            }
            catch (SqlException e)
            {
                _logger.LogError(e, "Observability, Database error while retrieving list of SQL Servers");
                this.RaiseMessageNoLogging("Observability, Database error while retrieving list of SQL Servers", 1);
                return;
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Observability, Exception while retrieving list of SQL Servers");
                this.RaiseMessageNoLogging("Observability, Exception while retrieving list of SQL Servers", 1);
                return;
            }



            // Display metrics
            string message = string.Join(";", metricsList.Select(m => $"|Server:{m.SqlName}|CPU:{m.SqlUsedCpuPercent:F2}%|Memory:{m.SqlUsedMemoryPercent:F2}%|"));
            this.RaiseMessageNoLogging($"{message}", 10);
        }

        /*
         * Returns the name of agent
         */
        public override string Name
        {
            get
            {
                return "Observability";
            }
        }

        /*
         * Custom method to get metrics for a single SQL server
         */
        private async Task<Metrics> GetMetricsAsync(int workspaceArtifactId)
        {
            return await Task.Run(() => GetMetrics(workspaceArtifactId));
        }

        private Metrics GetMetrics(int workspaceArtifactId)
        {
            // Get logger
            IAPILog _logger = this.Helper.GetLoggerFactory().GetLogger().ForContext<RelativityAgent>();

            //Get a dbContext for the workspace database
            IDBContext workspaceDbContext = Helper.GetDBContext(workspaceArtifactId);

            // Server query
            string sql_query_server_name = @"
                SELECT @@SERVERNAME AS [server_name];";

            // Get Server metric
            string sql_server_name = "";
            try
            {
                var dt = workspaceDbContext.ExecuteSqlStatementAsDataTable(sql_query_server_name);

                if (dt.Rows.Count > 0)
                {
                    sql_server_name = (string)dt.Rows[0]["server_name"];
                }
                else
                {
                    _logger.LogError("Observability, No Server data selected from database");
                    this.RaiseMessageNoLogging("Observability, No Server data selected from database", 1);
                    return null;
                }
            }
            catch (SqlException e)
            {
                _logger.LogError(e, "Observability, Database error while retrieving SQL Server data");
                this.RaiseMessageNoLogging("Observability, Database error while retrieving SQL Server data", 1);
                return null;
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Observability, Exception while retrieving SQL Server data");
                this.RaiseMessageNoLogging("Observability, Exception while retrieving SQL Server data", 1);
                return null;
            }



            // CPU query
            string sql_query_cpu = @"
                -- Take sample
                SELECT
                    [scheduler_id],
                    [cpu_id],
                    [total_cpu_usage_ms],
                    GETDATE() AS [sample_time]
                INTO [#cpu_sample]
                FROM [sys].[dm_os_schedulers]
                WHERE [status] = 'VISIBLE ONLINE';
                -- Wait for 1 second
                WAITFOR DELAY '00:00:01';
                -- Second sample and calculate percentage
                SELECT CAST(SUM([s3].[used_cpu_percent]) / COUNT([s3].[used_cpu_percent]) AS DECIMAL(5,2)) AS [used_cpu_percent]
                FROM (
                    SELECT CAST(([s2].[total_cpu_usage_ms] - [s1].[total_cpu_usage_ms]) * 100.0 / DATEDIFF(MILLISECOND, [s1].[sample_time], GETDATE()) * 1.00 AS DECIMAL(9, 4)) AS [used_cpu_percent]

                    FROM [#cpu_sample] [s1]
	                JOIN [sys].[dm_os_schedulers][s2] ON[s1].[scheduler_id] = [s2].[scheduler_id]

                    WHERE [s2].[status] = 'VISIBLE ONLINE'
                ) [s3];
                -- Drop sample
                DROP TABLE [#cpu_sample];";

            // Get CPU metrics
            decimal sql_used_cpu_percent = -1.0m;
            try
            {
                var dt = workspaceDbContext.ExecuteSqlStatementAsDataTable(sql_query_cpu);

                if (dt.Rows.Count > 0)
                {
                    sql_used_cpu_percent = (decimal)dt.Rows[0]["used_cpu_percent"];
                }
                else
                {
                    _logger.LogError("Observability, No CPU data selected from database");
                    this.RaiseMessageNoLogging("Observability, No CPU data selected from database", 1);
                    return null;
                }
            }
            catch (SqlException e)
            {
                _logger.LogError(e, "Observability, Database error while retrieving CPU data");
                this.RaiseMessageNoLogging("Observability, Database error while retrieving CPU data", 1);
                return null;
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Observability, Exception while retrieving CPU data");
                this.RaiseMessageNoLogging("Observability, Exception while retrieving CPU data", 1);
                return null;
            }



            // Memory query
            string sql_query_memory = @"
                SELECT CAST(([total_physical_memory_kb] - [available_physical_memory_kb]) * 100.00 / [total_physical_memory_kb] * 1.00 AS DECIMAL(5, 2)) AS [used_memory_percent]
                FROM [sys].[dm_os_sys_memory];";

            // Get Memory metrics
            decimal sql_used_memory_percent = -1.0m;
            try
            {
                var dt = workspaceDbContext.ExecuteSqlStatementAsDataTable(sql_query_memory);

                if (dt.Rows.Count > 0)
                {
                    sql_used_memory_percent = (decimal)dt.Rows[0]["used_memory_percent"];
                }
                else
                {
                    _logger.LogError("Observability, No Memory data selected from database");
                    this.RaiseMessageNoLogging("Observability, No Memory data selected from database", 1);
                    return null;
                }
            }
            catch (SqlException e)
            {
                _logger.LogError(e, "Observability, Database error while retrieving Memory data");
                this.RaiseMessageNoLogging("Observability, Database error while retrieving Memory data", 1);
                return null;
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Observability, Exception while retrieving Memory data");
                this.RaiseMessageNoLogging("Observability, Exception while retrieving Memory data", 1);
                return null;
            }

            return new Metrics
            {
                SqlName = sql_server_name,
                SqlUsedCpuPercent = sql_used_cpu_percent,
                SqlUsedMemoryPercent = sql_used_memory_percent
            };
        }
    }
}
