using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Data.SqlClient;
using System.Data;

namespace IPZ_3
{
    class Server
    {
        private const string connectionString = @"Server=.\SQLEXPRESS;Database=DistanceLearningDB;Trusted_Connection=True;";
        private TcpListener tcpListener;
        private int port;

        public Server(string ipAddress, int port)
        {
            tcpListener = new TcpListener(IPAddress.Parse(ipAddress), port);
            this.port = port;
        }

        public void Start()
        {
            try
            {
                using (SqlConnection conn = new SqlConnection(connectionString))
                {
                    conn.Open();
                    Console.WriteLine("Підключення до бази даних SQLEXPRESS - УСПІШНЕ.");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"!!!!!!!!!! ПОМИЛКА ПІДКЛЮЧЕННЯ ДО БД: {ex.Message} !!!!!!!!!!");
                Console.ReadKey();
                return;
            }

            tcpListener.Start();
            Console.WriteLine($"Сервер запущено на 127.0.0.1:{port}. Очікування підключень...");

            while (true)
            {
                TcpClient client = tcpListener.AcceptTcpClient();
                Console.WriteLine("Клієнт підключився.");
                Thread clientThread = new Thread(() => HandleClient(client));
                clientThread.Start();
            }
        }

        private void HandleClient(TcpClient client)
        {
            try
            {
                NetworkStream stream = client.GetStream();
                // Збільшуємо буфер до 64KB для великих лекцій
                byte[] buffer = new byte[65536];
                int bytesRead;

                while ((bytesRead = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    string request = Encoding.UTF8.GetString(buffer, 0, bytesRead);
                    Console.WriteLine($"[Клієнт]: {request}");

                    string response = ProcessRequest(request);

                    byte[] responseBytes = Encoding.UTF8.GetBytes(response);
                    stream.Write(responseBytes, 0, responseBytes.Length);
                    Console.WriteLine($"[Сервер]: {response}");
                }
            }
            catch (Exception ex) { Console.WriteLine($"Помилка клієнта: {ex.Message}"); }
            finally
            {
                client.Close();
                Console.WriteLine("Клієнт відключився.");
            }
        }

        private string ProcessRequest(string request)
        {
            string[] parts = request.Split('|');
            string command = parts[0];
            try
            {
                switch (command)
                {
                    // --- Студент ---
                    case "LOGIN": return HandleLogin(parts[1], parts[2]);
                    case "REGISTER": return HandleRegistration(parts[1], parts[2], parts[3], parts[4], parts[5]);
                    case "GET_COURSES": return HandleGetCourses();
                    case "GET_MATERIALS": return HandleGetMaterials(parts[1]);
                    case "GET_RESULTS": return HandleGetResults(parts[1]);
                    case "GET_TESTS": return HandleGetTests(parts[1]);
                    case "GET_TEST_QUESTIONS": return HandleGetTestQuestions(parts[1]);
                    case "SUBMIT_TEST": return HandleSubmitTest(parts[1], parts[2], parts[3]);

                    // --- Адміністратор ---
                    case "ADD_MATERIAL": return HandleAddMaterial(parts[1], parts[2], parts[3]);
                    case "ADD_TEST": return HandleAddTest(parts[1], parts[2]);
                    case "ADD_QUESTION": return HandleAddQuestion(parts);

                    default: return "ERROR|InvalidCommand";
                }
            }
            catch (Exception ex) { return $"ERROR|ProcessRequest: {ex.Message}"; }
        }

        // =========================================================
        //                 ФУНКЦІЇ ЛОГІКИ (Студент)
        // =========================================================

        private string HandleLogin(string email, string password) { try { using (SqlConnection conn = new SqlConnection(connectionString)) { conn.Open(); string sql = "SELECT StudentID FROM Students WHERE Email = @Email AND PasswordHash = @Password"; using (SqlCommand cmd = new SqlCommand(sql, conn)) { cmd.Parameters.AddWithValue("@Email", email); cmd.Parameters.AddWithValue("@Password", password); object result = cmd.ExecuteScalar(); if (result != null) return $"LOGIN_SUCCESS|{result.ToString()}"; else return "LOGIN_FAIL|Invalid credentials"; } } } catch (Exception ex) { return $"ERROR|HandleLogin: {ex.Message}"; } }
        private string HandleRegistration(string fullName, string email, string password, string specialty, string group) { try { using (SqlConnection conn = new SqlConnection(connectionString)) { conn.Open(); string checkSql = "SELECT COUNT(*) FROM Students WHERE Email = @Email"; using (SqlCommand checkCmd = new SqlCommand(checkSql, conn)) { checkCmd.Parameters.AddWithValue("@Email", email); if ((int)checkCmd.ExecuteScalar() > 0) return "REGISTER_FAIL|Email already exists"; } string insertSql = "INSERT INTO Students (FullName, Email, PasswordHash, Specialty, GroupName) VALUES (@FullName, @Email, @Password, @Specialty, @Group)"; using (SqlCommand insertCmd = new SqlCommand(insertSql, conn)) { insertCmd.Parameters.AddWithValue("@FullName", fullName); insertCmd.Parameters.AddWithValue("@Email", email); insertCmd.Parameters.AddWithValue("@Password", password); insertCmd.Parameters.AddWithValue("@Specialty", specialty); insertCmd.Parameters.AddWithValue("@Group", group); insertCmd.ExecuteNonQuery(); return "REGISTER_SUCCESS"; } } } catch (Exception ex) { return $"ERROR|HandleRegistration: {ex.Message}"; } }
        private string HandleGetCourses() { try { using (SqlConnection conn = new SqlConnection(connectionString)) { conn.Open(); string sql = "SELECT CourseID, CourseName FROM Courses"; using (SqlCommand cmd = new SqlCommand(sql, conn)) { StringBuilder response = new StringBuilder(); using (SqlDataReader reader = cmd.ExecuteReader()) { while (reader.Read()) response.Append($"{reader["CourseID"]},{reader["CourseName"]};"); } if (response.Length > 0) response.Length--; return $"COURSES_LIST|{response.ToString()}"; } } } catch (Exception ex) { return $"ERROR|HandleGetCourses: {ex.Message}"; } }

        // === ПОКРАЩЕНА ФУНКЦІЯ ОТРИМАННЯ МАТЕРІАЛІВ ===
        private string HandleGetMaterials(string courseId)
        {
            try
            {
                using (SqlConnection conn = new SqlConnection(connectionString))
                {
                    conn.Open();
                    string sql = "SELECT Title, Content FROM Materials WHERE CourseID = @CourseID";
                    using (SqlCommand cmd = new SqlCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@CourseID", courseId);
                        StringBuilder response = new StringBuilder();
                        using (SqlDataReader reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                // Замінюємо ВСІ небезпечні символи, щоб не ламати парсинг
                                string content = reader["Content"].ToString()
                                    .Replace(';', ':')
                                    .Replace('|', '/')
                                    .Replace('~', '-');
                                string title = reader["Title"].ToString()
                                    .Replace(';', ':')
                                    .Replace('|', '/')
                                    .Replace('~', '-');

                                // Використовуємо ~ як роздільник
                                response.Append($"{title}~{content};");
                            }
                        }
                        if (response.Length > 0) response.Length--;
                        return $"MATERIALS_LIST|{response.ToString()}";
                    }
                }
            }
            catch (Exception ex) { return $"ERROR|HandleGetMaterials: {ex.Message}"; }
        }

        private string HandleGetResults(string studentId) { try { using (SqlConnection conn = new SqlConnection(connectionString)) { conn.Open(); string sql = @"SELECT T.TestName, TR.Grade, TR.DateTaken FROM TestResults AS TR JOIN Tests AS T ON TR.TestID = T.TestID WHERE TR.StudentID = @StudentID ORDER BY TR.DateTaken DESC"; using (SqlCommand cmd = new SqlCommand(sql, conn)) { cmd.Parameters.AddWithValue("@StudentID", studentId); StringBuilder response = new StringBuilder(); using (SqlDataReader reader = cmd.ExecuteReader()) { while (reader.Read()) { response.Append($"{reader["TestName"]}~{reader["Grade"]}~{((DateTime)reader["DateTaken"]).ToShortDateString()};"); } } if (response.Length > 0) response.Length--; return $"RESULTS_LIST|{response.ToString()}"; } } } catch (Exception ex) { return $"ERROR|HandleGetResults: {ex.Message}"; } }
        private string HandleGetTests(string courseId) { try { using (SqlConnection conn = new SqlConnection(connectionString)) { conn.Open(); string sql = "SELECT TestID, TestName FROM Tests WHERE CourseID = @CourseID"; using (SqlCommand cmd = new SqlCommand(sql, conn)) { cmd.Parameters.AddWithValue("@CourseID", courseId); StringBuilder response = new StringBuilder(); using (SqlDataReader reader = cmd.ExecuteReader()) { while (reader.Read()) response.Append($"{reader["TestID"]},{reader["TestName"]};"); } if (response.Length > 0) response.Length--; return $"TESTS_LIST|{response.ToString()}"; } } } catch (Exception ex) { return $"ERROR|HandleGetTests: {ex.Message}"; } }
        private string HandleGetTestQuestions(string testId) { try { using (SqlConnection conn = new SqlConnection(connectionString)) { conn.Open(); string sql = @"SELECT Q.QuestionID, Q.QuestionText, A.AnswerID, A.AnswerText FROM Questions AS Q JOIN Answers AS A ON Q.QuestionID = A.QuestionID WHERE Q.TestID = @TestID ORDER BY Q.QuestionID, A.AnswerID"; using (SqlCommand cmd = new SqlCommand(sql, conn)) { cmd.Parameters.AddWithValue("@TestID", testId); StringBuilder response = new StringBuilder(); using (SqlDataReader reader = cmd.ExecuteReader()) { while (reader.Read()) { string qText = reader["QuestionText"].ToString().Replace(';', ':').Replace('|', '/').Replace(',', ' '); string aText = reader["AnswerText"].ToString().Replace(';', ':').Replace('|', '/').Replace(',', ' '); response.Append($"{reader["QuestionID"]},{qText},{reader["AnswerID"]},{aText};"); } } if (response.Length > 0) response.Length--; return $"QUESTIONS_LIST|{response.ToString()}"; } } } catch (Exception ex) { return $"ERROR|HandleGetTestQuestions: {ex.Message}"; } }

        private string HandleSubmitTest(string studentId, string testId, string answerIdsString)
        {
            try
            {
                string[] answerIds = answerIdsString.Split(',');
                using (SqlConnection conn = new SqlConnection(connectionString))
                {
                    conn.Open();
                    int totalQuestions = 0;
                    int correctAnswers = 0;
                    string countSql = "SELECT COUNT(DISTINCT QuestionID) FROM Answers WHERE QuestionID IN (SELECT QuestionID FROM Questions WHERE TestID = @TestID)";
                    using (SqlCommand cmd = new SqlCommand(countSql, conn))
                    {
                        cmd.Parameters.AddWithValue("@TestID", testId);
                        totalQuestions = (int)cmd.ExecuteScalar();
                    }
                    if (totalQuestions == 0) return "ERROR|Тест не має питань";
                    foreach (string answerId in answerIds)
                    {
                        if (string.IsNullOrEmpty(answerId)) continue;
                        string checkSql = "SELECT IsCorrect FROM Answers WHERE AnswerID = @AnswerID";
                        using (SqlCommand cmd = new SqlCommand(checkSql, conn))
                        {
                            cmd.Parameters.AddWithValue("@AnswerID", answerId);
                            object result = cmd.ExecuteScalar();
                            if (result != null && (bool)result == true) correctAnswers++;
                        }
                    }
                    decimal grade = 0;
                    if (totalQuestions > 0) grade = Math.Round(((decimal)correctAnswers / totalQuestions) * 100, 2);
                    string insertSql = "INSERT INTO TestResults (StudentID, TestID, Grade, DateTaken) VALUES (@StudentID, @TestID, @Grade, GETDATE())";
                    using (SqlCommand cmd = new SqlCommand(insertSql, conn))
                    {
                        cmd.Parameters.AddWithValue("@StudentID", studentId);
                        cmd.Parameters.AddWithValue("@TestID", testId);
                        cmd.Parameters.AddWithValue("@Grade", grade);
                        cmd.ExecuteNonQuery();
                    }
                    return $"TEST_GRADED|{grade.ToString()}";
                }
            }
            catch (Exception ex) { return $"ERROR|HandleSubmitTest: {ex.Message}"; }
        }

        // =========================================================
        //                 ФУНКЦІЇ ЛОГІКИ (Адміністратор)
        // =========================================================

        private string HandleAddMaterial(string courseId, string title, string content)
        {
            try
            {
                using (SqlConnection conn = new SqlConnection(connectionString))
                {
                    conn.Open();
                    string sql = "INSERT INTO Materials (CourseID, Title, Content) VALUES (@CourseID, @Title, @Content)";
                    using (SqlCommand cmd = new SqlCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@CourseID", courseId);
                        cmd.Parameters.AddWithValue("@Title", title);
                        cmd.Parameters.AddWithValue("@Content", content);
                        cmd.ExecuteNonQuery();
                    }
                    return "ADD_SUCCESS";
                }
            }
            catch (Exception ex) { return $"ERROR|AddMaterial: {ex.Message}"; }
        }

        private string HandleAddTest(string courseId, string testName)
        {
            try
            {
                using (SqlConnection conn = new SqlConnection(connectionString))
                {
                    conn.Open();
                    string sql = "INSERT INTO Tests (CourseID, TestName) VALUES (@CourseID, @TestName); SELECT SCOPE_IDENTITY();";
                    using (SqlCommand cmd = new SqlCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@CourseID", courseId);
                        cmd.Parameters.AddWithValue("@TestName", testName);
                        decimal newId = (decimal)cmd.ExecuteScalar();
                        return $"ADD_SUCCESS|{newId}";
                    }
                }
            }
            catch (Exception ex) { return $"ERROR|AddTest: {ex.Message}"; }
        }

        private string HandleAddQuestion(string[] parts)
        {
            try
            {
                string testId = parts[1];
                string questionText = parts[2];
                using (SqlConnection conn = new SqlConnection(connectionString))
                {
                    conn.Open();
                    string qSql = "INSERT INTO Questions (TestID, QuestionText) VALUES (@TestID, @QText); SELECT SCOPE_IDENTITY();";
                    decimal questionIdDec;
                    using (SqlCommand cmd = new SqlCommand(qSql, conn))
                    {
                        cmd.Parameters.AddWithValue("@TestID", testId);
                        cmd.Parameters.AddWithValue("@QText", questionText);
                        questionIdDec = (decimal)cmd.ExecuteScalar();
                    }
                    int questionId = Convert.ToInt32(questionIdDec);
                    string aSql = "INSERT INTO Answers (QuestionID, AnswerText, IsCorrect) VALUES (@QID, @AText, @IsCorr)";
                    for (int i = 3; i < 11; i += 2)
                    {
                        if (i + 1 >= parts.Length) break;
                        using (SqlCommand cmd = new SqlCommand(aSql, conn))
                        {
                            cmd.Parameters.AddWithValue("@QID", questionId);
                            cmd.Parameters.AddWithValue("@AText", parts[i]);
                            cmd.Parameters.AddWithValue("@IsCorr", parts[i + 1] == "1");
                            cmd.ExecuteNonQuery();
                        }
                    }
                    return "ADD_SUCCESS";
                }
            }
            catch (Exception ex) { return $"ERROR|AddQuestion: {ex.Message}"; }
        }

        static void Main(string[] args)
        {
            Server server = new Server("127.0.0.1", 8888);
            server.Start();
        }
    }
}