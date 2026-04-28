namespace APBD06.DTO;

public class UpdateAppointmentRequestDto
{
    public int IdPatient { get; set; }
    public int IdDoctor { get; set; }
    public DateTime AppointmentDate { get; set; }
    public string Status { get; set; } = "";
    public string Reason { get; set; } = "";
    public string? InternalNotes { get; set; }
}