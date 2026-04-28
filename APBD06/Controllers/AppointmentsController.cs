using APBD06.DTO;
using APBD06.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
namespace APBD06.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AppointmentsController : ControllerBase
{
    private readonly string _connectionString;

    public AppointmentsController(IConfiguration config)
    {
        _connectionString = config.GetConnectionString("DefaultConnection")!;
    }

    [HttpGet]
    public async Task<IActionResult> GetAppointments(
        [FromQuery] string? status,
        [FromQuery] string? patientLastName)
    {
        var result = new List<AppointmentListDto>();

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();

        var cmd = new SqlCommand(@"
        SELECT 
            a.IdAppointment,
            a.AppointmentDate,
            a.Status,
            a.Reason,
            p.FirstName + ' ' + p.LastName,
            p.Email
        FROM Appointments a
        JOIN Patients p ON p.IdPatient = a.IdPatient
        WHERE (@Status IS NULL OR a.Status = @Status)
          AND (@LastName IS NULL OR p.LastName = @LastName)
        ORDER BY a.AppointmentDate
    ", conn);

        cmd.Parameters.AddWithValue("@Status", (object?)status ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@LastName", (object?)patientLastName ?? DBNull.Value);

        await using var reader = await cmd.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            result.Add(new AppointmentListDto
            {
                IdAppointment = reader.GetInt32(0),
                AppointmentDate = reader.GetDateTime(1),
                Status = reader.GetString(2),
                Reason = reader.GetString(3),
                PatientFullName = reader.GetString(4),
                PatientEmail = reader.GetString(5)
            });
        }

        return Ok(result);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetAppointmentById(int id)
    {
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();

        var cmd = new SqlCommand(@"
        SELECT 
            a.IdAppointment,
            a.AppointmentDate,
            a.Status,
            a.Reason,
            a.InternalNotes,
            a.CreatedAt,
            p.Email,
            p.PhoneNumber,
            d.LicenseNumber
        FROM Appointments a
        JOIN Patients p ON p.IdPatient = a.IdPatient
        JOIN Doctors d ON d.IdDoctor = a.IdDoctor
        WHERE a.IdAppointment = @Id
    ", conn);

        cmd.Parameters.Add("@Id", System.Data.SqlDbType.Int).Value = id;

        await using var reader = await cmd.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
            return NotFound();

        var result = new AppointmentDetailsDto
        {
            IdAppointment = reader.GetInt32(0),
            AppointmentDate = reader.GetDateTime(1),
            Status = reader.GetString(2),
            Reason = reader.GetString(3),
            InternalNotes = reader.IsDBNull(4) ? null : reader.GetString(4),
            CreatedAt = reader.GetDateTime(5),
            PatientEmail = reader.GetString(6),
            PatientPhone = reader.GetString(7),
            DoctorLicense = reader.GetString(8)
        };

        return Ok(result);
    }

    [HttpPost]
    public async Task<IActionResult> CreateAppointment(CreateAppointmentRequestDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Reason) || dto.Reason.Length > 250)
            return BadRequest(new ErrorResponseDto { Message = "Invalid reason" });

        if (dto.AppointmentDate < DateTime.Now)
            return BadRequest(new ErrorResponseDto { Message = "Date cannot be in the past" });

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();

        var checkPatient = new SqlCommand(
            "SELECT COUNT(1) FROM Patients WHERE IdPatient=@Id AND IsActive=1", conn);
        checkPatient.Parameters.AddWithValue("@Id", dto.IdPatient);

        if ((int)await checkPatient.ExecuteScalarAsync() == 0)
            return BadRequest(new ErrorResponseDto { Message = "Patient not found or inactive" });

        var checkDoctor = new SqlCommand(
            "SELECT COUNT(1) FROM Doctors WHERE IdDoctor=@Id AND IsActive=1", conn);
        checkDoctor.Parameters.AddWithValue("@Id", dto.IdDoctor);

        if ((int)await checkDoctor.ExecuteScalarAsync() == 0)
            return BadRequest(new ErrorResponseDto { Message = "Doctor not found or inactive" });

        var conflict = new SqlCommand(@"
        SELECT COUNT(1)
        FROM Appointments
        WHERE IdDoctor=@Doc
          AND AppointmentDate=@Date
          AND Status='Scheduled'", conn);

        conflict.Parameters.AddWithValue("@Doc", dto.IdDoctor);
        conflict.Parameters.AddWithValue("@Date", dto.AppointmentDate);

        if ((int)await conflict.ExecuteScalarAsync() > 0)
            return Conflict(new ErrorResponseDto { Message = "Doctor already has appointment at this time" });

        var cmd = new SqlCommand(@"
        INSERT INTO Appointments
        (IdPatient, IdDoctor, AppointmentDate, Status, Reason)
        VALUES (@P, @D, @Date, 'Scheduled', @Reason)
    ", conn);

        cmd.Parameters.AddWithValue("@P", dto.IdPatient);
        cmd.Parameters.AddWithValue("@D", dto.IdDoctor);
        cmd.Parameters.AddWithValue("@Date", dto.AppointmentDate);
        cmd.Parameters.AddWithValue("@Reason", dto.Reason);

        await cmd.ExecuteNonQueryAsync();

        return Created("", null);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateAppointment(int id, UpdateAppointmentRequestDto dto)
    {
        var validStatuses = new[] { "Scheduled", "Completed", "Cancelled" };
        if (!validStatuses.Contains(dto.Status))
            return BadRequest(new ErrorResponseDto { Message = "Invalid status" });

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();

        var check = new SqlCommand(
            "SELECT AppointmentDate, Status FROM Appointments WHERE IdAppointment=@Id", conn);
        check.Parameters.AddWithValue("@Id", id);

        await using var reader = await check.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
            return NotFound();

        var currentDate = reader.GetDateTime(0);
        var currentStatus = reader.GetString(1);

        await reader.CloseAsync();

        if (currentStatus == "Completed" && dto.AppointmentDate != currentDate)
            return Conflict(new ErrorResponseDto { Message = "Cannot change date of completed appointment" });

        var patientCmd = new SqlCommand(
            "SELECT COUNT(1) FROM Patients WHERE IdPatient=@Id AND IsActive=1", conn);
        patientCmd.Parameters.AddWithValue("@Id", dto.IdPatient);

        if ((int)await patientCmd.ExecuteScalarAsync() == 0)
            return BadRequest(new ErrorResponseDto { Message = "Invalid patient" });

        var doctorCmd = new SqlCommand(
            "SELECT COUNT(1) FROM Doctors WHERE IdDoctor=@Id AND IsActive=1", conn);
        doctorCmd.Parameters.AddWithValue("@Id", dto.IdDoctor);

        if ((int)await doctorCmd.ExecuteScalarAsync() == 0)
            return BadRequest(new ErrorResponseDto { Message = "Invalid doctor" });

        if (dto.AppointmentDate != currentDate)
        {
            var conflict = new SqlCommand(@"
            SELECT COUNT(1)
            FROM Appointments
            WHERE IdDoctor=@Doc
              AND AppointmentDate=@Date
              AND IdAppointment<>@Id
              AND Status='Scheduled'", conn);

            conflict.Parameters.AddWithValue("@Doc", dto.IdDoctor);
            conflict.Parameters.AddWithValue("@Date", dto.AppointmentDate);
            conflict.Parameters.AddWithValue("@Id", id);

            if ((int)await conflict.ExecuteScalarAsync() > 0)
                return Conflict(new ErrorResponseDto { Message = "Doctor already has appointment at this time" });
        }

        var cmd = new SqlCommand(@"
        UPDATE Appointments
        SET IdPatient=@P,
            IdDoctor=@D,
            AppointmentDate=@Date,
            Status=@Status,
            Reason=@Reason,
            InternalNotes=@Notes
        WHERE IdAppointment=@Id
    ", conn);

        cmd.Parameters.AddWithValue("@P", dto.IdPatient);
        cmd.Parameters.AddWithValue("@D", dto.IdDoctor);
        cmd.Parameters.AddWithValue("@Date", dto.AppointmentDate);
        cmd.Parameters.AddWithValue("@Status", dto.Status);
        cmd.Parameters.AddWithValue("@Reason", dto.Reason);
        cmd.Parameters.AddWithValue("@Notes", (object?)dto.InternalNotes ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Id", id);

        await cmd.ExecuteNonQueryAsync();

        return Ok();
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteAppointment(int id)
    {
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();

        var check = new SqlCommand(
            "SELECT Status FROM Appointments WHERE IdAppointment=@Id", conn);
        check.Parameters.AddWithValue("@Id", id);

        var statusObj = await check.ExecuteScalarAsync();

        if (statusObj == null)
            return NotFound();

        if (statusObj.ToString() == "Completed")
            return Conflict(new ErrorResponseDto { Message = "Cannot delete completed appointment" });

        var cmd = new SqlCommand(
            "DELETE FROM Appointments WHERE IdAppointment=@Id", conn);
        cmd.Parameters.AddWithValue("@Id", id);

        await cmd.ExecuteNonQueryAsync();

        return NoContent();
    }
}