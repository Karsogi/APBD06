namespace APBD06.DTO;

public class AppointmentListDto
{
    public int IdAppointment { get; set; }
    public DateTime AppointmentDate { get; set; }
    public string Status { get; set; } = "";
    public string Reason { get; set; } = "";
    public string PatientFullName { get; set; } = "";
    public string PatientEmail { get; set; } = "";
}