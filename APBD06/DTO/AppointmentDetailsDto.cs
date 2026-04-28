namespace APBD06.DTOs;

public class AppointmentDetailsDto
{
    public int IdAppointment { get; set; }
    public DateTime AppointmentDate { get; set; }
    public string Status { get; set; } = "";
    public string Reason { get; set; } = "";
    public string? InternalNotes { get; set; }
    public DateTime CreatedAt { get; set; }
    public string PatientEmail { get; set; } = "";
    public string PatientPhone { get; set; } = "";
    public string DoctorLicense { get; set; } = "";
}