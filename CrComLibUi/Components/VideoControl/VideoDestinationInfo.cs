using GoblinApplication.Base;

namespace CrComLibUi.Components.VideoControl;


internal class VideoDestinationInfo(string id, string label, string icon, List<string> tags)
	: InfoContainer(id, label, icon, tags)
{
	public string CurrentSourceId { get; set; } = string.Empty;
}