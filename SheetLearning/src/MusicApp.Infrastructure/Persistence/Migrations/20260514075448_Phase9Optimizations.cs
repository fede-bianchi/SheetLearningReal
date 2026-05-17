using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MusicApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase9Optimizations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // sessions: drop FK, drop old index, create new composite index, recreate FK
            migrationBuilder.DropForeignKey(
                name: "FK_sessions_users_user_id",
                table: "sessions");

            migrationBuilder.DropIndex(
                name: "IX_sessions_user_id",
                table: "sessions");

            migrationBuilder.CreateIndex(
                name: "IX_Sessions_UserExpiry",
                table: "sessions",
                columns: new[] { "user_id", "expires_at" });

            migrationBuilder.AddForeignKey(
                name: "FK_sessions_users_user_id",
                table: "sessions",
                column: "user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            // notifications: drop FK, drop old index, create new composite index, recreate FK
            migrationBuilder.DropForeignKey(
                name: "FK_notifications_users_user_id",
                table: "notifications");

            migrationBuilder.DropIndex(
                name: "IX_notifications_user_id",
                table: "notifications");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_UserArchivedCreated",
                table: "notifications",
                columns: new[] { "user_id", "is_archived", "created_at" });

            migrationBuilder.AddForeignKey(
                name: "FK_notifications_users_user_id",
                table: "notifications",
                column: "user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            // lesson_bookings: drop FK for student_id, drop old index, create new composite
            migrationBuilder.DropForeignKey(
                name: "FK_lesson_bookings_users_student_id",
                table: "lesson_bookings");

            migrationBuilder.DropIndex(
                name: "IX_lesson_bookings_student_id",
                table: "lesson_bookings");

            migrationBuilder.CreateIndex(
                name: "IX_LessonBookings_StudentStato",
                table: "lesson_bookings",
                columns: new[] { "student_id", "stato" });

            migrationBuilder.AddForeignKey(
                name: "FK_lesson_bookings_users_student_id",
                table: "lesson_bookings",
                column: "student_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // lesson_bookings: drop FK for teacher_id, drop old index, create new composite
            migrationBuilder.DropForeignKey(
                name: "FK_lesson_bookings_users_teacher_id",
                table: "lesson_bookings");

            migrationBuilder.DropIndex(
                name: "IX_lesson_bookings_teacher_id",
                table: "lesson_bookings");

            migrationBuilder.CreateIndex(
                name: "IX_LessonBookings_TeacherStato",
                table: "lesson_bookings",
                columns: new[] { "teacher_id", "stato" });

            migrationBuilder.AddForeignKey(
                name: "FK_lesson_bookings_users_teacher_id",
                table: "lesson_bookings",
                column: "teacher_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // chat_messages: drop FK, drop old index, create new composite
            migrationBuilder.DropForeignKey(
                name: "FK_chat_messages_chats_chat_id",
                table: "chat_messages");

            migrationBuilder.DropIndex(
                name: "IX_chat_messages_chat_id",
                table: "chat_messages");

            migrationBuilder.CreateIndex(
                name: "IX_ChatMessages_ChatCreated",
                table: "chat_messages",
                columns: new[] { "chat_id", "created_at" });

            migrationBuilder.AddForeignKey(
                name: "FK_chat_messages_chats_chat_id",
                table: "chat_messages",
                column: "chat_id",
                principalTable: "chats",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            // attempts: drop FK, drop old index, create new composite
            migrationBuilder.DropForeignKey(
                name: "FK_attempts_users_user_id",
                table: "attempts");

            migrationBuilder.DropIndex(
                name: "IX_attempts_user_id",
                table: "attempts");

            migrationBuilder.CreateIndex(
                name: "IX_Attempts_UserExerciseCreated",
                table: "attempts",
                columns: new[] { "user_id", "exercise_type_id", "created_at" });

            migrationBuilder.AddForeignKey(
                name: "FK_attempts_users_user_id",
                table: "attempts",
                column: "user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // sessions: drop FK, drop new index, recreate old index, recreate FK
            migrationBuilder.DropForeignKey(
                name: "FK_sessions_users_user_id",
                table: "sessions");

            migrationBuilder.DropIndex(
                name: "IX_Sessions_UserExpiry",
                table: "sessions");

            migrationBuilder.CreateIndex(
                name: "IX_sessions_user_id",
                table: "sessions",
                column: "user_id");

            migrationBuilder.AddForeignKey(
                name: "FK_sessions_users_user_id",
                table: "sessions",
                column: "user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            // notifications: drop FK, drop new index, recreate old index, recreate FK
            migrationBuilder.DropForeignKey(
                name: "FK_notifications_users_user_id",
                table: "notifications");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_UserArchivedCreated",
                table: "notifications");

            migrationBuilder.CreateIndex(
                name: "IX_notifications_user_id",
                table: "notifications",
                column: "user_id");

            migrationBuilder.AddForeignKey(
                name: "FK_notifications_users_user_id",
                table: "notifications",
                column: "user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            // lesson_bookings student: drop FK, drop new index, recreate old index, recreate FK
            migrationBuilder.DropForeignKey(
                name: "FK_lesson_bookings_users_student_id",
                table: "lesson_bookings");

            migrationBuilder.DropIndex(
                name: "IX_LessonBookings_StudentStato",
                table: "lesson_bookings");

            migrationBuilder.CreateIndex(
                name: "IX_lesson_bookings_student_id",
                table: "lesson_bookings",
                column: "student_id");

            migrationBuilder.AddForeignKey(
                name: "FK_lesson_bookings_users_student_id",
                table: "lesson_bookings",
                column: "student_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // lesson_bookings teacher: drop FK, drop new index, recreate old index, recreate FK
            migrationBuilder.DropForeignKey(
                name: "FK_lesson_bookings_users_teacher_id",
                table: "lesson_bookings");

            migrationBuilder.DropIndex(
                name: "IX_LessonBookings_TeacherStato",
                table: "lesson_bookings");

            migrationBuilder.CreateIndex(
                name: "IX_lesson_bookings_teacher_id",
                table: "lesson_bookings",
                column: "teacher_id");

            migrationBuilder.AddForeignKey(
                name: "FK_lesson_bookings_users_teacher_id",
                table: "lesson_bookings",
                column: "teacher_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // chat_messages: drop FK, drop new index, recreate old index, recreate FK
            migrationBuilder.DropForeignKey(
                name: "FK_chat_messages_chats_chat_id",
                table: "chat_messages");

            migrationBuilder.DropIndex(
                name: "IX_ChatMessages_ChatCreated",
                table: "chat_messages");

            migrationBuilder.CreateIndex(
                name: "IX_chat_messages_chat_id",
                table: "chat_messages",
                column: "chat_id");

            migrationBuilder.AddForeignKey(
                name: "FK_chat_messages_chats_chat_id",
                table: "chat_messages",
                column: "chat_id",
                principalTable: "chats",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            // attempts: drop FK, drop new index, recreate old index, recreate FK
            migrationBuilder.DropForeignKey(
                name: "FK_attempts_users_user_id",
                table: "attempts");

            migrationBuilder.DropIndex(
                name: "IX_Attempts_UserExerciseCreated",
                table: "attempts");

            migrationBuilder.CreateIndex(
                name: "IX_attempts_user_id",
                table: "attempts",
                column: "user_id");

            migrationBuilder.AddForeignKey(
                name: "FK_attempts_users_user_id",
                table: "attempts",
                column: "user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
